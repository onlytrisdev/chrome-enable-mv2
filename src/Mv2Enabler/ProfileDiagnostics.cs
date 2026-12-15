using System.Text.Json;

namespace Mv2Enabler;

internal enum Mv2Status { NoRecordedBlock, ManifestOnly, MultipleReasons, OtherDisabled, Unknown }
internal sealed record Mv2Entry(string Label, Mv2Status Status);
internal sealed record ProfileSnapshot(string DirectoryName, IReadOnlyList<Mv2Entry> Entries, bool Incomplete,
    int Unclassified = 0);
internal sealed record ProfileScan(IReadOnlyList<ProfileSnapshot> Profiles, bool Incomplete)
{
    internal ProfileScan ForProfile(string? name)
    {
        if (name is null) return this;
        var matches = Profiles.Where(p => p.DirectoryName.Equals(name, StringComparison.OrdinalIgnoreCase)).ToArray();
        return new(matches, Incomplete || matches.Length == 0);
    }

    // Deliberately project only numeric fields, known states and counts. The local UI
    // contains profile/extension labels; neither it nor the raw analyzer log is shareable.
    internal string SupportReport(AnalysisReport? analysis, Version launcher, ChromeSessionState session)
    {
        var entries = Profiles.SelectMany(p => p.Entries).ToArray();
        return JsonSerializer.Serialize(new
        {
            Schema = 1,
            Launcher = launcher.ToString(),
            Chrome = Version.TryParse(analysis?.Version, out var version) ? version.ToString() : null,
            Analysis = analysis is null ? "Unavailable" : analysis.Success ? "Supported" : "Unsupported",
            analysis?.CacheHit,
            analysis?.SemanticMatchCount,
            Session = session.ToString(),
            Profiles = Profiles.Count,
            Unclassified = Profiles.Sum(p => p.Unclassified),
            Incomplete = Incomplete || Profiles.Any(p => p.Incomplete),
            Mv2 = Enum.GetValues<Mv2Status>().ToDictionary(status => status.ToString(),
                status => entries.Count(e => e.Status == status))
        }, new JsonSerializerOptions { WriteIndented = true });
    }
}

internal static class ProfileDiagnostics
{
    internal static ChromeSessionState InspectSession(ChromeInstallation installation, IReadOnlyList<string> arguments)
    {
        try { return RunningChromeSession.Inspect(installation, arguments).State; }
        catch (Exception error) when (ChromeProcessScope.IsInspectionFailure(error) || error is InvalidDataException)
        {
            return ChromeSessionState.Unknown;
        }
    }

    internal static ProfileScan Read(ChromeProfileSelection selection)
    {
        var profiles = new List<ProfileSnapshot>();
        try
        {
            foreach (var directory in selection.ProfileDirectories().Order(StringComparer.OrdinalIgnoreCase))
            {
                var entries = new List<Mv2Entry>();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var incomplete = false;
                var unclassified = 0;
                var found = false;
                foreach (var file in new[] { "Secure Preferences", "Preferences" })
                {
                    var path = Path.Combine(directory, file);
                    try
                    {
                        if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
                            throw new InvalidDataException("Linked preference file.");
                        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                        found = true;
                        if (stream.Length > 32 * 1024 * 1024) throw new InvalidDataException("Oversize preference file.");
                        using var data = JsonDocument.Parse(stream);
                        var root = data.RootElement;
                        if (!root.TryGetProperty("extensions", out var extensions) ||
                            !extensions.TryGetProperty("settings", out var settings)) continue;
                        foreach (var item in settings.EnumerateObject())
                        {
                            if (!seen.Add(item.Name)) continue;
                            if (item.Value.ValueKind != JsonValueKind.Object) { incomplete = true; continue; }
                            var status = Classify(item.Value, out var missingVersion);
                            if (status is null)
                            {
                                if (missingVersion) unclassified++;
                                continue;
                            }
                            var label = item.Name;
                            if (item.Value.TryGetProperty("manifest", out var manifest) &&
                                manifest.ValueKind == JsonValueKind.Object &&
                                manifest.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String &&
                                name.GetString() is { Length: > 0 and <= 120 } text && !text.Any(char.IsControl) &&
                                !text.StartsWith("__MSG_", StringComparison.Ordinal))
                                label = text;
                            entries.Add(new(label, status.Value));
                        }
                    }
                    catch (FileNotFoundException) { }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                        JsonException or InvalidOperationException or InvalidDataException)
                    {
                        incomplete = true;
                    }
                }
                if (found || incomplete)
                    profiles.Add(new(Path.GetFileName(directory), entries, incomplete, unclassified));
            }
            return new(profiles, selection.DirectoryName is not null && profiles.Count == 0);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(profiles, true);
        }
    }

    private static Mv2Status? Classify(JsonElement entry, out bool missingVersion)
    {
        const int unsupported = ChromeProfileRepair.UnsupportedManifestVersionReason;
        var version = entry.TryGetProperty("manifest", out var manifest) && manifest.ValueKind == JsonValueKind.Object &&
                      manifest.TryGetProperty("manifest_version", out var number) && number.ValueKind == JsonValueKind.Number &&
                      number.TryGetInt32(out var parsed) ? parsed : 0;
        missingVersion = version == 0;
        if (!missingVersion && version != 2) return null;
        var mask = 0;
        if (entry.TryGetProperty("disable_reasons", out var reasons))
        {
            if (reasons.ValueKind == JsonValueKind.Array)
            {
                foreach (var reason in reasons.EnumerateArray())
                {
                    if (reason.ValueKind != JsonValueKind.Number || !reason.TryGetInt32(out var value) || value < 0)
                        return version == 2 ? Mv2Status.Unknown : null;
                    mask |= value;
                }
            }
            else if (reasons.ValueKind != JsonValueKind.Number || !reasons.TryGetInt32(out mask) || mask < 0)
                return version == 2 ? Mv2Status.Unknown : null;
        }
        if ((mask & unsupported) != 0)
            return mask == unsupported ? Mv2Status.ManifestOnly : Mv2Status.MultipleReasons;
        if (version != 2) return null;
        if (mask != 0) return Mv2Status.OtherDisabled;
        if (entry.TryGetProperty("state", out var state))
        {
            if (state.ValueKind != JsonValueKind.Number || !state.TryGetInt32(out var value)) return Mv2Status.Unknown;
            if (value == 0) return Mv2Status.OtherDisabled;
            if (value != 1) return Mv2Status.Unknown;
        }
        return Mv2Status.NoRecordedBlock;
    }
}
