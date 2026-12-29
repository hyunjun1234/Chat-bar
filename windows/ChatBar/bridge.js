// Runs in Google Chat before its own scripts.
(() => {
  // The unread badge that Chat puts on an installed web app's icon. WebView2 has no such icon,
  // so Chat Bar shows it in the tray.
  const send = message => {
    try { window.chrome.webview.postMessage(message); } catch { /* not in Chat Bar */ }
    return Promise.resolve();
  };
  const report = count => send('badge:' + count);
  const define = (name, value) =>
    Object.defineProperty(Navigator.prototype, name, { value, configurable: true, writable: true });

  define('setAppBadge', count => {
    // Without a number the page asks for a plain dot.
    const number = count === undefined ? 1 : Math.trunc(Number(count));
    return report(Number.isFinite(number) && number > 0 ? number : 0);
  });
  define('clearAppBadge', () => report(0));

  // WebView2 tells Chat Bar about page notifications but not about these, so turn them into one.
  if (window.ServiceWorkerRegistration && window.Notification) {
    ServiceWorkerRegistration.prototype.showNotification = (title, { body, icon, tag, silent } = {}) => {
      new Notification(title, { body, icon, tag, silent });
      return send('worker notification');
    };
  }
})();
