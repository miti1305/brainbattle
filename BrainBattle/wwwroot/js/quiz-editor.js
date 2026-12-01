// F8 (Farin): quiz editor (Views/Quizzes/Edit.cshtml).
// Saves with the QuizController JSON actions: POST /api/quizzes, PUT /api/quizzes/{id},
// POST /api/quizzes/{id}/publish | unpublish | import-csv.
(function () {
  'use strict';
  const page = BB.data('page-data');
  const root = document.getElementById('quiz-editor');
  const categories = page.categories || [];
  const id = page.quiz ? page.quiz._id : null;
  const quiz = page.quiz
    ? { ...page.quiz, questions: (page.quiz.questions || []).map((q) => ({ ...q, options: [...(q.options || [])] })) }
    : { title: '', description: '', category: '', difficulty: 'medium', status: 'draft', questions: [] };
  let message = null; // { type, text }
  let errors = [];
  let csvMode = 'append';

  const CSV_TEMPLATE = 'text,type,optionA,optionB,optionC,optionD,correct,explanation,imageUrl\n"What is 2 + 2?",mcq,3,4,5,6,B,"2 + 2 = 4",\n"The sun is a star",truefalse,,,,,True,,\n';
  const emptyQuestion = () => ({ text: '', type: 'mcq', options: ['', '', '', ''], correctIndex: 0, explanation: '', imageUrl: '' });
  const esc = BB.esc;
  const sel = (value, current) => (value === current ? 'selected' : '');

  function questionHtml(q, i) {
    const options = q.options.map((opt, j) => `
      <div class="col-md-6"><div class="input-group">
        <span class="input-group-text"><input type="radio" class="form-check-input mt-0" name="correct-${i}" data-q="${i}" data-correct="${j}" ${q.correctIndex === j ? 'checked' : ''} title="Correct answer"></span>
        <input class="form-control" data-q="${i}" data-option="${j}" placeholder="Option ${String.fromCharCode(65 + j)}" value="${esc(opt)}" ${q.type === 'truefalse' ? 'readonly' : ''}>
        ${q.type !== 'truefalse' && q.options.length > 2 ? `<button type="button" class="btn btn-outline-secondary" data-q="${i}" data-remove-option="${j}">×</button>` : ''}
      </div></div>`).join('');
    return `<div class="card mb-3"><div class="card-body">
      <div class="d-flex justify-content-between mb-2"><strong>Question ${i + 1}</strong>
        <button type="button" class="btn btn-sm btn-link text-danger" data-remove-question="${i}">Remove</button></div>
      <div class="row g-2">
        <div class="col-md-9"><input class="form-control" data-q="${i}" data-field="text" placeholder="Question text" value="${esc(q.text)}"></div>
        <div class="col-md-3"><select class="form-select" data-q="${i}" data-type>
          <option value="mcq" ${sel('mcq', q.type)}>Multiple choice</option>
          <option value="truefalse" ${sel('truefalse', q.type)}>True / False</option>
          <option value="image" ${sel('image', q.type)}>Image question</option></select></div>
        ${q.type === 'image' ? `<div class="col-12"><input class="form-control" data-q="${i}" data-field="imageUrl" placeholder="Image URL (https://...)" value="${esc(q.imageUrl)}"></div>` : ''}
        ${options}
        ${q.type !== 'truefalse' && q.options.length < 6 ? `<div class="col-12"><button type="button" class="btn btn-sm btn-link" data-add-option="${i}">+ Add option</button></div>` : ''}
        <div class="col-12"><input class="form-control" data-q="${i}" data-field="explanation" placeholder="Explanation shown after answering (optional)" value="${esc(q.explanation)}"></div>
      </div></div></div>`;
  }

  function render() {
    const statusBadge = id ? ` <span class="badge bg-${quiz.status === 'published' ? 'success' : 'secondary'} fs-6">${esc(quiz.status)}</span>` : '';
    root.innerHTML = `
      <div class="d-flex justify-content-between align-items-center mb-3">
        <h2 class="mb-0">${id ? 'Edit quiz' : 'New quiz'}${statusBadge}</h2>
        <div class="d-flex gap-2">
          <button type="button" class="btn btn-outline-primary" id="qe-save">Save${id ? '' : ' draft'}</button>
          ${id && quiz.status !== 'published' ? '<button type="button" class="btn btn-success" id="qe-publish">Publish</button>' : ''}
          ${id && quiz.status === 'published' ? '<button type="button" class="btn btn-outline-secondary" id="qe-unpublish">Unpublish</button>' : ''}
        </div>
      </div>
      ${message ? `<div class="alert alert-${message.type}">${esc(message.text)}</div>` : ''}
      ${errors.length ? `<ul class="alert alert-warning ps-4">${errors.map((e) => `<li>${esc(e)}</li>`).join('')}</ul>` : ''}
      <div class="card card-body mb-3"><div class="row g-2">
        <div class="col-md-6"><input class="form-control" data-field="title" placeholder="Title" value="${esc(quiz.title)}"></div>
        <div class="col-md-3"><select class="form-select" data-field="category"><option value="">Category...</option>
          ${categories.map((c) => `<option value="${c._id}" ${sel(c._id, quiz.category)}>${esc(c.name)}</option>`).join('')}</select></div>
        <div class="col-md-3"><select class="form-select" data-field="difficulty">
          <option value="easy" ${sel('easy', quiz.difficulty)}>Easy</option>
          <option value="medium" ${sel('medium', quiz.difficulty)}>Medium</option>
          <option value="hard" ${sel('hard', quiz.difficulty)}>Hard</option></select></div>
        <div class="col-12"><textarea class="form-control" data-field="description" placeholder="Description">${esc(quiz.description)}</textarea></div>
      </div></div>
      ${id ? `<div class="card card-body mb-3"><h6>Import questions from CSV</h6>
        <div class="d-flex gap-2 align-items-center flex-wrap">
          <input type="file" accept=".csv,text/csv" class="form-control" style="max-width:320px" id="qe-csv">
          <select class="form-select" style="max-width:200px" id="qe-csv-mode">
            <option value="append" ${sel('append', csvMode)}>Add to existing</option>
            <option value="replace" ${sel('replace', csvMode)}>Replace all questions</option></select>
          <a class="small" download="brainbattle-questions-template.csv" href="data:text/csv;charset=utf-8,${encodeURIComponent(CSV_TEMPLATE)}">Download template</a>
        </div></div>` : ''}
      ${quiz.questions.map(questionHtml).join('')}
      <button type="button" class="btn btn-outline-success" id="qe-add">+ Add question</button>`;
    wire();
  }

  // Typing only updates the data (no redraw, so the cursor stays in place).
  function wire() {
    root.querySelectorAll('[data-field]').forEach((el) => {
      const handler = () => {
        const field = el.dataset.field;
        if (el.dataset.q !== undefined) quiz.questions[Number(el.dataset.q)][field] = el.value;
        else quiz[field] = el.value;
      };
      el.addEventListener('input', handler);
      el.addEventListener('change', handler);
    });
    root.querySelectorAll('[data-option]').forEach((el) => {
      el.addEventListener('input', () => { quiz.questions[Number(el.dataset.q)].options[Number(el.dataset.option)] = el.value; });
    });
    root.querySelectorAll('[data-correct]').forEach((el) => {
      el.addEventListener('change', () => { quiz.questions[Number(el.dataset.q)].correctIndex = Number(el.dataset.correct); });
    });
    root.querySelectorAll('[data-type]').forEach((el) => {
      el.addEventListener('change', () => {
        const q = quiz.questions[Number(el.dataset.q)];
        if (el.value === 'truefalse') Object.assign(q, { type: 'truefalse', options: ['True', 'False'], correctIndex: 0 });
        else Object.assign(q, { type: el.value, options: q.options.length < 2 ? ['', ''] : q.options });
        render();
      });
    });
    root.querySelectorAll('[data-remove-option]').forEach((el) => {
      el.onclick = () => {
        const q = quiz.questions[Number(el.dataset.q)];
        const j = Number(el.dataset.removeOption);
        q.options.splice(j, 1);
        if (q.correctIndex >= j && q.correctIndex > 0) q.correctIndex -= 1;
        render();
      };
    });
    root.querySelectorAll('[data-add-option]').forEach((el) => {
      el.onclick = () => { quiz.questions[Number(el.dataset.addOption)].options.push(''); render(); };
    });
    root.querySelectorAll('[data-remove-question]').forEach((el) => {
      el.onclick = () => { quiz.questions.splice(Number(el.dataset.removeQuestion), 1); render(); };
    });
    document.getElementById('qe-add').onclick = () => { quiz.questions.push(emptyQuestion()); render(); };
    document.getElementById('qe-save').onclick = () => save().catch(showError);
    const publishBtn = document.getElementById('qe-publish');
    if (publishBtn) publishBtn.onclick = publish;
    const unpublishBtn = document.getElementById('qe-unpublish');
    if (unpublishBtn) unpublishBtn.onclick = unpublish;
    const csv = document.getElementById('qe-csv');
    if (csv) {
      csv.onchange = onCsv;
      document.getElementById('qe-csv-mode').onchange = (e) => { csvMode = e.target.value; };
    }
  }

  function showError(err) {
    const list = err?.data?.errors || [];
    errors = list.map((r) => (typeof r === 'string' ? r : `Row ${r.row}: ${r.message}`));
    message = { type: 'danger', text: err.message };
    render();
  }

  async function save() {
    errors = [];
    const body = { title: quiz.title, description: quiz.description, category: quiz.category, difficulty: quiz.difficulty, questions: quiz.questions };
    if (id) {
      await BB.api('PUT', `/api/quizzes/${id}`, body);
      message = { type: 'success', text: 'Saved' };
      render();
    } else {
      const res = await BB.api('POST', '/api/quizzes', body);
      window.location.href = `/my-quizzes/${res.quiz._id}/edit`;
    }
  }

  async function publish() {
    try {
      await save();
      const res = await BB.api('POST', `/api/quizzes/${id}/publish`);
      quiz.status = res.quiz.status;
      message = { type: 'success', text: 'Published! Players can now find this quiz.' };
      render();
    } catch (err) {
      showError(err);
    }
  }

  async function unpublish() {
    try {
      const res = await BB.api('POST', `/api/quizzes/${id}/unpublish`);
      quiz.status = res.quiz.status;
      quiz.isOfficial = res.quiz.isOfficial;
      message = { type: 'info', text: 'Moved back to draft' };
      render();
    } catch (err) {
      showError(err);
    }
  }

  function onCsv(e) {
    const file = e.target.files[0];
    if (!file) return;
    const reader = new FileReader();
    reader.onload = async () => {
      errors = [];
      try {
        const res = await BB.api('POST', `/api/quizzes/${id}/import-csv`, { csv: reader.result, mode: csvMode });
        quiz.questions = res.quiz.questions.map((q) => ({ ...q, options: [...q.options] }));
        message = { type: 'success', text: `Imported ${res.imported} question(s)` };
        render();
      } catch (err) {
        showError(err);
      }
    };
    reader.readAsText(file);
  }

  render();
})();
