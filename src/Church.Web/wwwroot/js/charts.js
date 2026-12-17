// Draws <canvas data-chart='{"type","labels","series":[{"name","data"}],"valueLabel"}'> with the local
// Chart.js copy. No inline scripts (strict CSP): the page puts the figures in the attribute.
// Series colors follow a fixed, color-blind-checked order and are never cycled; every chart also
// has a table view on the page, so color is never the only way to read it.
(() => {
  if (typeof Chart === 'undefined') return;

  const palette = ['#257de0', '#f47230', '#00b894', '#f2a600', '#ee7fac', '#008a17', '#6a4ce2', '#ec4647'];
  const styles = getComputedStyle(document.body);
  const text = styles.getPropertyValue('--bs-body-color').trim() || '#212529';
  const muted = styles.getPropertyValue('--bs-secondary-color').trim() || '#6c757d';
  const grid = 'rgba(0, 0, 0, 0.08)';
  const number = new Intl.NumberFormat('en-US');

  Chart.defaults.font.family = styles.fontFamily;
  Chart.defaults.font.size = 14;
  Chart.defaults.color = muted;

  document.querySelectorAll('canvas[data-chart]').forEach((canvas) => {
    let data;
    try {
      data = JSON.parse(canvas.dataset.chart);
    } catch {
      return;
    }

    const isLine = data.type === 'line';
    const many = data.series.length > 1;
    // Dense lines: markers would merge into a dotted band and hide the line, so they appear on hover only.
    const dense = data.labels.length > 16;
    new Chart(canvas, {
      type: data.type,
      data: {
        labels: data.labels,
        datasets: data.series.slice(0, palette.length).map((series, i) => ({
          label: series.name,
          data: series.data,
          borderColor: palette[i],
          backgroundColor: palette[i],
          borderWidth: 2,
          pointRadius: dense ? 0 : 4,
          pointHoverRadius: 6,
          pointHitRadius: 10,
          pointBorderColor: '#fff',
          pointBorderWidth: 2,
          spanGaps: true,
          tension: 0,
          borderRadius: isLine ? 0 : 4,
          borderSkipped: 'start',
          maxBarThickness: 32,
        })),
      },
      options: {
        responsive: true,
        maintainAspectRatio: false,
        interaction: { mode: 'index', intersect: false },
        plugins: {
          legend: {
            display: many,
            position: 'top',
            align: 'start',
            labels: { color: text, usePointStyle: true, boxWidth: 10, boxHeight: 10, padding: 16 },
          },
          tooltip: {
            backgroundColor: '#fff',
            titleColor: text,
            bodyColor: text,
            borderColor: 'rgba(0, 0, 0, 0.15)',
            borderWidth: 1,
            padding: 10,
            usePointStyle: true,
            callbacks: {
              label: (item) => ` ${item.dataset.label}: ${item.raw === null ? 'not counted' : number.format(item.raw)}`,
            },
          },
        },
        scales: {
          x: {
            grid: { display: false },
            ticks: { maxRotation: 0, autoSkip: true, autoSkipPadding: 12 },
          },
          y: {
            beginAtZero: true,
            grid: { color: grid },
            border: { display: false },
            ticks: { precision: 0, callback: (value) => number.format(value) },
            title: { display: true, text: data.valueLabel, color: muted },
          },
        },
      },
    });
  });
})();
