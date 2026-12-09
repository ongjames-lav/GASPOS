// Runtime settings, read by the page before the app starts. Safe to edit on the server.
//   apiPort: the API's IIS port, on the same host the page was opened from (recommended).
//   apiBase: or a full address, e.g. "http://192.168.1.20:5090" (the host must match the page's host).
// Leave both out when the web app and API share one origin (dev server, single-site IIS).
window.ILAW_CONFIG = {
  // apiPort: 5090,
};
