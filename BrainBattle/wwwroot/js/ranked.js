// F2 (Abrar): ranked queue page (Views/Ranked/Index.cshtml).
// Hub events: matchmaking:found { matchId }, matchmaking:timeout { message }, matchmaking:error { message }
(function () {
  'use strict';
  const page = BB.data('page-data');
  const $ = (id) => document.getElementById(id);
  let waited = page.waitedSeconds;
  let ticker = null;

  // Same rule as the server: 100 + step every 10 s, max 600.
  const range = () => Math.min(600, 100 + page.rangeStep * Math.floor(waited / 10));

  function showMessage(text) {
    $('ranked-message').textContent = text || '';
    $('ranked-message').classList.toggle('d-none', !text);
  }

  function setSearching(on) {
    $('ranked-idle').classList.toggle('d-none', on);
    $('ranked-searching').classList.toggle('d-none', !on);
    clearInterval(ticker);
    if (on) {
      const draw = () => { $('ranked-waited').textContent = waited; $('ranked-range').textContent = range(); };
      draw();
      ticker = setInterval(() => { waited += 1; draw(); }, 1000);
    }
  }

  $('ranked-join').onclick = async () => {
    showMessage('');
    try {
      const res = await BB.api('POST', '/api/matchmaking/join', { categoryId: $('ranked-category').value || undefined });
      if (res.status === 'in_match') { window.location.href = `/battle/${res.matchId}`; return; }
      waited = 0;
      setSearching(true);
    } catch (err) {
      showMessage(err.message);
    }
  };

  $('ranked-leave').onclick = async () => {
    await BB.api('POST', '/api/matchmaking/leave').catch(() => {});
    setSearching(false);
  };

  BB.on('matchmaking:found', ({ matchId }) => { window.location.href = `/battle/${matchId}`; });
  BB.on('matchmaking:timeout', ({ message }) => { setSearching(false); showMessage(message); });
  BB.on('matchmaking:error', ({ message }) => { setSearching(false); showMessage(message); });

  if (page.inQueue) setSearching(true);
})();
