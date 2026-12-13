// F15 (Mim): draws the analytics charts with Chart.js (Views/Analytics/Index.cshtml).
// The statistics are written into the page by AnalyticsController (PlayerStats as JSON).
(function () {
  'use strict';
  const stats = BB.data('page-data');
  if (!stats || !window.Chart) return;
  const day = (d) => new Date(d).toLocaleDateString();

  if (stats.rating) document.getElementById('rating-value').textContent = `${stats.rating.rating} (${stats.rating.tier})`;

  new Chart(document.getElementById('chart-categories'), {
    type: 'bar',
    data: {
      labels: stats.categories.map((c) => c.category),
      datasets: [{ label: 'Accuracy %', data: stats.categories.map((c) => c.accuracy), backgroundColor: '#0d6efd' }],
    },
    options: { scales: { y: { min: 0, max: 100 } }, plugins: { legend: { display: false } } },
  });

  const ratingCanvas = document.getElementById('chart-rating');
  if (ratingCanvas) {
    new Chart(ratingCanvas, {
      type: 'line',
      data: {
        labels: stats.ratingHistory.map((r) => day(r.date)),
        datasets: [{ label: 'Rating', data: stats.ratingHistory.map((r) => r.rating), borderColor: '#198754', tension: 0.2 }],
      },
      options: { plugins: { legend: { display: false } } },
    });
  }

  new Chart(document.getElementById('chart-recent'), {
    type: 'bar',
    data: {
      labels: stats.recent.map((m) => day(m.date)),
      datasets: [{
        label: 'Score',
        data: stats.recent.map((m) => m.score),
        backgroundColor: stats.recent.map((m) => (m.result === 'win' ? '#198754' : m.result === 'draw' ? '#ffc107' : '#6c757d')),
      }],
    },
    options: { plugins: { legend: { display: false } } },
  });
})();
