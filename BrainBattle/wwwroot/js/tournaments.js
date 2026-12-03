// F11 (Mim): tournament page (Views/Tournaments/Details.cshtml).
// Hub event tournament:matchStarted { tournamentId, matchId, from } -> "Join now" message.
(function () {
  'use strict';
  const { tournamentId } = BB.data('page-data');
  BB.on('tournament:matchStarted', (d) => {
    if (d.tournamentId !== tournamentId) return;
    const box = document.getElementById('tournament-notice');
    box.innerHTML = `${BB.esc(d.from)} started your tournament match. <a href="/battle/${encodeURIComponent(d.matchId)}">Join now</a>`;
    box.classList.remove('d-none');
  });
})();
