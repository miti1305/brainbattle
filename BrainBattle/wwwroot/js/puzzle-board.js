// F6 (Farin): plays one puzzle attempt (sudoku, crossword or word search). Used by F6 and F7 pages.
//   PuzzleBoard.mount(element, attemptView, { onSolved(result) })
// attemptView comes from PuzzleService.View (never contains the solution unless the player gave up).
// Every move is sent to /api/puzzles/attempts/{id}/move, which validates and autosaves it.
(function () {
  'use strict';
  const key = (r, c) => `${r},${c}`;
  const esc = BB.esc;

  function lineCells(a, b) {
    const dr = Math.sign(b[0] - a[0]);
    const dc = Math.sign(b[1] - a[1]);
    const len = Math.max(Math.abs(b[0] - a[0]), Math.abs(b[1] - a[1]));
    const straight = a[0] === b[0] || a[1] === b[1] || Math.abs(b[0] - a[0]) === Math.abs(b[1] - a[1]);
    if (!straight) return null;
    return Array.from({ length: len + 1 }, (_, i) => [a[0] + dr * i, a[1] + dc * i]);
  }

  function mount(root, initial, options = {}) {
    let att = initial;
    const id = att.attemptId;
    const url = (action) => `/api/puzzles/attempts/${id}/${action}`;
    let message = null;          // { type, text }
    let conflicts = new Set();   // sudoku cells breaking a rule
    let start = null;            // word search: first clicked letter
    let found = att.foundCells || [];
    let hintCell = null;
    let solution = att.solution || null;
    let clock = null;

    root.innerHTML = '<div id="pz-toolbar" class="d-flex flex-wrap gap-2 align-items-center mb-3"></div><div id="pz-message"></div><div id="pz-board"></div>';
    const toolbar = root.querySelector('#pz-toolbar');
    const messageBox = root.querySelector('#pz-message');
    const board = root.querySelector('#pz-board');

    const finished = () => att.solved || att.gaveUp;

    function setMessage(type, text) {
      message = text ? { type, text } : null;
      messageBox.innerHTML = message ? `<div class="alert alert-${message.type} py-2">${esc(message.text)}</div>` : '';
    }

    function elapsedText() {
      const s = Math.max(0, Math.floor((Date.now() - new Date(att.startedAt).getTime()) / 1000));
      return `${Math.floor(s / 60)}:${String(s % 60).padStart(2, '0')}`;
    }

    function drawToolbar() {
      toolbar.innerHTML = `<span class="badge bg-dark text-capitalize">${esc(att.type)}</span>
        <span class="badge bg-secondary text-capitalize">${esc(att.difficulty)}</span>
        ${att.isDaily ? '<span class="badge bg-warning text-dark">Daily</span>' : ''}
        ${!finished() ? `<span class="small text-muted">⏱ <span id="pz-clock">${elapsedText()}</span></span>` : ''}
        ${att.solved ? `<span class="badge bg-success">Solved · ${att.score} pts</span>` : ''}
        ${att.gaveUp ? '<span class="badge bg-danger">Gave up</span>' : ''}
        <div class="ms-auto d-flex gap-2">${!finished() ? `
          <button type="button" class="btn btn-sm btn-outline-info" id="pz-hint" ${att.hintsUsed >= att.maxHints ? 'disabled' : ''}>Hint (${att.maxHints - att.hintsUsed} left)</button>
          <button type="button" class="btn btn-sm btn-success" id="pz-check">Check</button>
          <button type="button" class="btn btn-sm btn-outline-danger" id="pz-giveup">Give up</button>` : ''}</div>`;
      const h = toolbar.querySelector('#pz-hint');
      if (h) h.onclick = hint;
      const c = toolbar.querySelector('#pz-check');
      if (c) c.onclick = check;
      const g = toolbar.querySelector('#pz-giveup');
      if (g) g.onclick = surrender;
      clearInterval(clock);
      if (!finished()) clock = setInterval(() => { const el = document.getElementById('pz-clock'); if (el) el.textContent = elapsedText(); }, 1000);
    }

    // ---------- drawing ----------
    function cellClass(r, c, extra) {
      const list = ['puzzle-cell'];
      if (extra) list.push(extra);
      if (conflicts.has(key(r, c))) list.push('conflict');
      if (hintCell === key(r, c)) list.push('hint');
      return list.join(' ');
    }

    function drawSudoku() {
      const grid = solution && solution.grid ? solution.grid : att.state.grid;
      let html = '<div class="text-center"><div class="puzzle-grid sudoku" style="grid-template-columns:repeat(9,38px)">';
      grid.forEach((row, r) => row.forEach((v, c) => {
        const given = att.data.givens[r][c] !== 0;
        const box = `${c % 3 === 2 && c < 8 ? ' box-right' : ''}${r % 3 === 2 && r < 8 ? ' box-bottom' : ''}`;
        html += `<div class="${cellClass(r, c, (given ? 'given' : '') + box)}" data-cell="${key(r, c)}">
          <input value="${v || ''}" maxlength="1" inputmode="numeric" data-r="${r}" data-c="${c}" ${given || finished() ? 'readonly' : ''}
            style="${given ? 'font-weight:700' : 'color:#0d6efd;font-weight:400'}"></div>`;
      }));
      board.innerHTML = `${html}</div></div>`;
      board.querySelectorAll('input[data-r]').forEach((input) => {
        input.addEventListener('input', () => {
          input.value = input.value.replace(/[^1-9]/g, '').slice(0, 1);
          setCell(Number(input.dataset.r), Number(input.dataset.c), input.value);
        });
      });
    }

    function drawCrossword() {
      const grid = solution && solution.grid ? solution.grid : att.state.grid;
      const layout = att.data.layout;
      let html = `<div class="row g-4"><div class="col-md-6 text-center"><div class="puzzle-grid" style="grid-template-columns:repeat(${att.data.cols},38px)">`;
      layout.forEach((row, r) => row.forEach((cell, c) => {
        if (!cell) {
          html += '<div class="puzzle-cell block"></div>';
          return;
        }
        html += `<div class="${cellClass(r, c)}" data-cell="${key(r, c)}">${cell.number ? `<span class="num">${cell.number}</span>` : ''}
          <input value="${esc(grid[r][c] || '')}" maxlength="1" data-r="${r}" data-c="${c}" ${finished() ? 'readonly' : ''}></div>`;
      }));
      html += '</div></div><div class="col-md-6 small">';
      ['across', 'down'].forEach((dir) => {
        html += `<div class="mb-3"><h6 class="text-capitalize">${dir}</h6>${att.data.clues[dir]
          .map((cl) => `<div><strong>${cl.number}.</strong> ${esc(cl.clue)} (${cl.length})</div>`).join('')}</div>`;
      });
      board.innerHTML = `${html}</div></div>`;
      board.querySelectorAll('input[data-r]').forEach((input) => {
        input.addEventListener('input', () => {
          input.value = input.value.replace(/[^a-zA-Z]/g, '').slice(0, 1).toUpperCase();
          setCell(Number(input.dataset.r), Number(input.dataset.c), input.value);
        });
      });
    }

    function drawWordSearch() {
      const foundKeys = new Set(found.flatMap((f) => f.cells.map(([r, c]) => key(r, c))));
      const solvedKeys = solution && solution.placements ? new Set(solution.placements.flatMap((p) => p.cells.map(([r, c]) => key(r, c)))) : new Set();
      const size = att.data.grid.length;
      let html = `<div class="row g-4"><div class="col-md-8 text-center"><div class="puzzle-grid wordsearch" style="grid-template-columns:repeat(${size},34px)">`;
      att.data.grid.forEach((row, r) => row.forEach((ch, c) => {
        const k = key(r, c);
        let extra = '';
        if (foundKeys.has(k)) extra = 'found';
        else if (solvedKeys.has(k)) extra = 'hint';
        if (start && start[0] === r && start[1] === c) extra = 'selected';
        if (hintCell === k) extra = 'hint';
        html += `<div class="puzzle-cell ${extra}" style="width:34px;height:34px" data-r="${r}" data-c="${c}">${esc(ch)}</div>`;
      }));
      html += `</div>${!finished() ? '<p class="small text-muted text-center mt-2">Click the first letter, then the last letter of a word.</p>' : ''}</div>`;
      html += `<div class="col-md-4"><h6>Words (${att.state.found.length}/${att.data.words.length})</h6><ul class="list-unstyled">
        ${att.data.words.map((wd) => `<li class="${att.state.found.includes(wd) ? 'text-success text-decoration-line-through' : ''}">${esc(wd)}</li>`).join('')}</ul></div></div>`;
      board.innerHTML = html;
      board.querySelectorAll('[data-r]').forEach((cell) => {
        cell.onclick = () => clickLetter(Number(cell.dataset.r), Number(cell.dataset.c));
      });
    }

    function drawBoard() {
      if (att.type === 'sudoku') drawSudoku();
      else if (att.type === 'crossword') drawCrossword();
      else drawWordSearch();
    }

    function drawAll() {
      drawToolbar();
      setMessage(message?.type, message?.text);
      drawBoard();
    }

    // Updates conflict highlighting without redrawing (keeps the cursor in the cell).
    function refreshCellClasses() {
      board.querySelectorAll('[data-cell]').forEach((el) => {
        el.classList.toggle('conflict', conflicts.has(el.dataset.cell));
        el.classList.toggle('hint', hintCell === el.dataset.cell);
      });
    }

    // ---------- actions ----------
    async function setCell(r, c, value) {
      att.state.grid[r][c] = att.type === 'sudoku' ? Number(value) || 0 : value.toUpperCase();
      try {
        const res = await BB.api('POST', url('move'), { row: r, col: c, value });
        att.state = res.state;
        conflicts.delete(key(r, c));
        (res.conflicts || []).forEach(([rr, cc]) => conflicts.add(key(rr, cc)));
        if (res.conflicts && res.conflicts.length) conflicts.add(key(r, c));
        if (!res.conflicts || res.conflicts.length === 0) {
          // a fixed cell may also fix the cells it was clashing with
          conflicts = new Set([...conflicts].filter((k) => {
            const [rr, cc] = k.split(',').map(Number);
            return att.state.grid[rr][cc] !== 0;
          }));
        }
        refreshCellClasses();
        setMessage(res.valid ? null : 'warning', res.valid ? null : (res.message || 'Invalid move'));
      } catch (err) {
        setMessage('danger', err.message);
      }
    }

    async function clickLetter(r, c) {
      if (finished()) return;
      if (!start) {
        start = [r, c];
        drawBoard();
        return;
      }
      const cells = lineCells(start, [r, c]);
      start = null;
      if (!cells || cells.length < 2) {
        setMessage('warning', 'Select the first and last letter of a word in a straight line');
        drawBoard();
        return;
      }
      try {
        const res = await BB.api('POST', url('move'), { cells });
        att.state = res.state;
        if (res.valid) {
          found = [...found, { word: res.word, cells: res.cells }];
          setMessage('success', `Found ${res.word}!`);
        } else {
          setMessage('warning', res.message);
        }
      } catch (err) {
        setMessage('danger', err.message);
      }
      drawBoard();
    }

    async function hint() {
      try {
        const res = await BB.api('POST', url('hint'));
        att.state = res.state;
        att.hintsUsed = res.hintsUsed;
        if (res.hint.word) {
          hintCell = key(res.hint.cell[0], res.hint.cell[1]);
          setMessage('info', `${res.hint.word} starts at the highlighted letter`);
        } else {
          hintCell = key(res.hint.row, res.hint.col);
          conflicts.delete(hintCell);
          setMessage('info', 'One cell has been filled in for you');
        }
        drawToolbar();
        drawBoard();
      } catch (err) {
        setMessage('danger', err.message);
      }
    }

    async function check() {
      try {
        const res = await BB.api('POST', url('check'));
        if (res.solved) {
          att.solved = true;
          att.score = res.score;
          drawToolbar();
          drawBoard();
          setMessage('success', `Solved! Score: ${res.score}${res.streak ? ` · Daily streak: ${res.streak.current} 🔥` : ''}`);
          options.onSolved?.(res);
        } else {
          setMessage('warning', res.message);
        }
      } catch (err) {
        setMessage('danger', err.message);
      }
    }

    async function surrender() {
      if (!window.confirm('Give up and see the solution?')) return;
      try {
        const res = await BB.api('POST', url('give-up'));
        solution = res.solution;
        att.gaveUp = true;
        drawAll();
      } catch (err) {
        setMessage('danger', err.message);
      }
    }

    drawAll();
  }

  window.PuzzleBoard = { mount };

  // Puzzles/Play.cshtml: start automatically with the attempt written into the page.
  document.addEventListener('DOMContentLoaded', () => {
    const el = document.getElementById('puzzle-board');
    if (el && el.dataset.autostart) mount(el, BB.data('puzzle-data'));
  });
})();
