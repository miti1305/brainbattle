// F7 (Farin): Daily Challenge page (Views/Daily/Index.cshtml).
// "Start" creates (or resumes) my only attempt for today and shows the F6 puzzle board.
(function () {
  'use strict';
  const button = document.getElementById('daily-start');
  if (!button) return; // already played today

  button.onclick = async () => {
    const error = document.getElementById('daily-error');
    error.classList.add('d-none');
    try {
      const res = await BB.api('POST', '/api/daily/start');
      document.getElementById('daily-start-card').remove();
      // After solving, reload so the streak and the ranking are up to date.
      PuzzleBoard.mount(document.getElementById('daily-board'), res.attempt, {
        onSolved: () => setTimeout(() => window.location.reload(), 2500),
      });
    } catch (err) {
      error.textContent = err.message;
      error.classList.remove('d-none');
    }
  };
})();
