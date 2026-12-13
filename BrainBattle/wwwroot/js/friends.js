// F12 (Mim): live parts of the Friends page (Views/Friends/Index.cshtml).
// - hub event friend:challenge { from, roomCode } -> shows a "join room" message
// - every 15 s refreshes the online dots from GET /api/friends
(function () {
  'use strict';
  BB.on('friend:challenge', (c) => {
    const box = document.getElementById('friend-challenge');
    box.innerHTML = `<strong>${BB.esc(c.from)}</strong> challenged you! <a href="/rooms/${encodeURIComponent(c.roomCode)}">Join room ${BB.esc(c.roomCode)}</a>`;
    box.classList.remove('d-none');
  });

  if (!document.querySelector('[data-online-dot]')) return;
  setInterval(async () => {
    try {
      const { friends } = await BB.api('GET', '/api/friends');
      friends.forEach((f) => {
        const dot = document.querySelector(`[data-online-dot="${f.userId}"]`);
        const text = document.querySelector(`[data-online-text="${f.userId}"]`);
        if (dot) dot.className = `d-inline-block rounded-circle me-2 bg-${f.online ? 'success' : 'secondary'}`;
        if (text) text.textContent = f.online ? 'online' : 'offline';
      });
    } catch { /* ignore */ }
  }, 15000);
})();
