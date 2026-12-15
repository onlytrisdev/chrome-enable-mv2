chrome.runtime.onInstalled.addListener(() => {
  chrome.storage.local.set({ mv2BackgroundStartedAt: Date.now() });
});

chrome.browserAction.setBadgeText({ text: "MV2" });
chrome.browserAction.setBadgeBackgroundColor({ color: "#16803a" });

function blockTestRequest({ url }) {
  if (!/^http:\/\/127\.0\.0\.1:\d+\/mv2-check\/[a-f0-9]{32}\/block$/.test(url)) return {};
  globalThis.mv2LastBlocked = url;
  return { cancel: true };
}

chrome.webRequest.onBeforeRequest.addListener(
  blockTestRequest,
  { urls: ["http://127.0.0.1/mv2-check/*"], types: ["main_frame"] },
  ["blocking"]
);
globalThis.mv2BlockingReady = chrome.webRequest.onBeforeRequest.hasListener(blockTestRequest);
