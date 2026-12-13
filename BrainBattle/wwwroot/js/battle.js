// F1 (Abrar): live battle screen (Views/Battle/Play.cshtml).
// Hub calls:    battle:join {matchId}, battle:answer {matchId, qIndex, choice}, battle:leave {matchId}
// Hub events:   battle:state, battle:starting, battle:question, battle:answered, battle:reveal,
//               battle:finished, battle:playerLeft, battle:cancelled
(function () {
  'use strict';
  const page = BB.data('page-data');
  const root = document.getElementById('battle');
  const matchId = page.matchId;
  const meId = page.meId;

  let state = null;     // public match state from the server
  let question = null;  // { index, total, question, timeLimit, startedAt }
  let selected = null;  // my choice for the current question
  let reveal = null;    // { index, correctIndex, explanation }
  let countdown = null; // seconds before the first question
  let notice = '';
  let error = '';
  let offset = 0;       // server clock - browser clock
  let timer = null;
  let countdownId = null;

  const syncClock = (serverTime) => { if (serverTime) offset = serverTime - Date.now(); };
  const same = (a, b) => String(a) === String(b);
  const me = () => (state ? state.players.find((p) => same(p.user, meId)) : null);

  function scoreboard(players, showAnswered) {
    const sorted = [...players].sort((a, b) => b.score - a.score);
    return `<ul class="list-group">${sorted.map((p) => {
      const resultColor = p.result === 'win' ? 'success' : p.result === 'draw' ? 'warning' : 'secondary';
      return `<li class="list-group-item d-flex justify-content-between align-items-center ${same(p.user, meId) ? 'list-group-item-primary' : ''}">
        <span>${BB.esc(p.username)}
          ${p.forfeited ? '<span class="badge bg-danger ms-2">left</span>' : ''}
          ${!p.forfeited && !p.connected ? '<span class="badge bg-secondary ms-2">offline</span>' : ''}
          ${showAnswered && p.answeredCurrent ? '<span class="badge bg-info ms-2">answered</span>' : ''}
          ${p.result ? `<span class="badge ms-2 bg-${resultColor}">${BB.esc(p.result)}</span>` : ''}
        </span><strong>${p.score}</strong></li>`;
    }).join('')}</ul>`;
  }

  function stopTimer() { if (timer) { timer.stop(); timer = null; } }

  function render() {
    if (error) {
      stopTimer();
      root.innerHTML = `<div class="alert alert-danger">${BB.esc(error)}</div><a href="/battle">Back</a>`;
      return;
    }
    if (!state) return;
    const mine = me();

    if (state.status === 'finished' || state.status === 'cancelled') {
      stopTimer();
      const change = mine && mine.ratingAfter != null && mine.ratingBefore != null ? mine.ratingAfter - mine.ratingBefore : null;
      const text = { win: 'You won! 🎉', draw: 'It is a draw.', loss: 'You lost this time.', forfeit: 'You left the match.' }[mine?.result] || '';
      let back = '';
      if (state.mode === 'ranked') back = '<a class="btn btn-outline-primary" href="/ranked">Play ranked again</a>';
      if (state.mode === 'private') back = '<a class="btn btn-outline-primary" href="/rooms">Back to rooms</a>';
      if (state.mode === 'tournament' && state.tournament) back = `<a class="btn btn-outline-primary" href="/tournaments/${state.tournament}">Back to tournament</a>`;
      root.innerHTML = `<div style="max-width:640px">
        <h2 class="mb-1">${state.status === 'cancelled' ? 'Match cancelled' : 'Match finished'}</h2>
        <p class="lead">${text}${change !== null ? ` <span class="ms-2 badge bg-${change >= 0 ? 'success' : 'danger'}">${change >= 0 ? '+' : ''}${change} rating</span>` : ''}</p>
        ${scoreboard(state.players, false)}
        <div class="d-flex gap-2 mt-3">
          ${state.status === 'finished' ? `<a class="btn btn-primary" href="/history/${state._id}">Review answers</a>` : ''}${back}
        </div></div>`;
      return;
    }

    let main = '';
    if (state.status === 'waiting') {
      main = `<div class="card card-body text-center">${countdown !== null ? `<h3>Starting in ${countdown}...</h3>` : '<h5>Waiting for all players to join...</h5>'}</div>`;
    } else if (state.status === 'active' && question) {
      main = `<div id="battle-timer"></div><div id="battle-question"></div>
        ${selected !== null && !reveal ? '<p class="text-muted mt-2">Answer locked. Waiting for others...</p>' : ''}
        ${reveal && reveal.explanation ? `<div class="alert alert-info mt-3">${BB.esc(reveal.explanation)}</div>` : ''}`;
    }

    root.innerHTML = `<div class="d-flex justify-content-between align-items-center mb-3">
        <h4 class="mb-0">Battle <span class="badge bg-secondary">${BB.esc(state.mode)}</span></h4>
        <button class="btn btn-sm btn-outline-danger" id="battle-leave">Leave</button></div>
      ${notice ? `<div class="alert alert-warning py-2">${BB.esc(notice)}</div>` : ''}
      <div class="row g-4"><div class="col-lg-8">${main}</div>
        <div class="col-lg-4"><h6>Scores</h6>${scoreboard(state.players, !reveal)}</div></div>`;
    document.getElementById('battle-leave').onclick = leave;

    if (state.status === 'active' && question) {
      BB.questionCard(document.getElementById('battle-question'), question.question, {
        number: question.index + 1,
        total: question.total,
        selectedIndex: selected,
        correctIndex: reveal ? reveal.correctIndex : null,
        disabled: selected !== null || !!reveal || mine?.forfeited,
        onAnswer: answer,
      });
      const timerEl = document.getElementById('battle-timer');
      if (!reveal) {
        const left = Math.max(0, Math.ceil(question.timeLimit - (Date.now() + offset - new Date(question.startedAt).getTime()) / 1000));
        stopTimer();
        timer = BB.timer(timerEl, question.timeLimit, null, left);
      } else {
        stopTimer();
      }
    }
  }

  function answer(choice) {
    if (selected !== null || reveal || !question) return;
    selected = choice;
    render();
    BB.invoke('battle:answer', { matchId, qIndex: question.index, choice })
      .then((res) => { if (!res?.ok) { notice = res?.message || 'Answer not accepted'; render(); } })
      .catch((e) => { notice = e.message; render(); });
  }

  function leave() {
    if (!window.confirm('Leave the match? You will lose by forfeit.')) return;
    BB.invoke('battle:leave', { matchId }).finally(() => { window.location.href = '/battle'; });
  }

  BB.on('battle:state', (s) => {
    syncClock(s.serverTime);
    state = s;
    if (s.status === 'active' && s.question) {
      question = { index: s.currentIndex, total: s.totalQuestions, question: s.question, timeLimit: s.questionTime, startedAt: s.questionStartedAt };
    }
    render();
  });
  BB.on('battle:starting', ({ inMs }) => {
    countdown = Math.round(inMs / 1000);
    clearInterval(countdownId);
    countdownId = setInterval(() => {
      countdown -= 1;
      if (countdown <= 0) clearInterval(countdownId);
      render();
    }, 1000);
    render();
  });
  BB.on('battle:question', (q) => {
    syncClock(q.serverTime);
    clearInterval(countdownId);
    countdown = null;
    reveal = null;
    selected = null;
    question = q;
    if (state) {
      state.status = 'active';
      state.currentIndex = q.index;
      state.players.forEach((p) => { p.answeredCurrent = false; });
    }
    render();
  });
  BB.on('battle:answered', ({ userId }) => {
    if (!state) return;
    state.players.forEach((p) => { if (same(p.user, userId)) p.answeredCurrent = true; });
    render();
  });
  BB.on('battle:reveal', (r) => {
    reveal = r;
    if (state) state.players = r.players;
    render();
  });
  BB.on('battle:finished', (s) => {
    state = s;
    question = null;
    render();
  });
  BB.on('battle:playerLeft', () => { notice = 'A player left the match.'; render(); });
  BB.on('battle:cancelled', ({ reason }) => { error = `Match cancelled: ${reason}`; render(); });

  const join = () => BB.invoke('battle:join', { matchId })
    .then((res) => { if (!res?.ok) { error = res?.message || 'Could not join the match'; render(); } })
    .catch(() => { error = 'Could not connect to the live server. Refresh the page.'; render(); });
  join();
  document.addEventListener('bb:reconnected', join); // rejoin after a short network drop
})();
