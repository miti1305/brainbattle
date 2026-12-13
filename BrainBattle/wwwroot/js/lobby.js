// F4 (Abrar): live lobby (Views/Rooms/Lobby.cshtml).
// Hub calls:  lobby:subscribe {code}   Hub events: lobby:update, lobby:started {matchId}, lobby:kicked
(function () {
  'use strict';
  const { code } = BB.data('page-data');

  document.getElementById('copy-code').onclick = () => navigator.clipboard?.writeText(code);

  BB.on('lobby:update', () => window.location.reload()); // reload so the page shows the new players/settings
  BB.on('lobby:started', ({ matchId }) => { window.location.href = `/battle/${matchId}`; });
  BB.on('lobby:kicked', () => {
    window.alert('The host removed you from the room.');
    window.location.href = '/rooms';
  });

  const subscribe = () => BB.invoke('lobby:subscribe', { code }).catch(() => {});
  subscribe();
  document.addEventListener('bb:reconnected', subscribe);
})();
