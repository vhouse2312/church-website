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
  const money = new Intl.NumberFormat('en-US', { style: 'currency', currency: 'USD' });
  const moneyShort = new Intl.NumberFormat('en-US', { style: 'currency', currency: 'USD', notation: 'compact', maximumFractionDigits: 1 });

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
    const horizontal = !isLine && data.horizontal === true;
    const isMoney = data.format === 'currency';
    const full = (value) => (isMoney ? money.format(value) : number.format(value));
    const tick = (value) => (isMoney ? moneyShort.format(value) : number.format(value));
    const valueAxis = {
      beginAtZero: true,
      grid: { color: grid },
      border: { display: false },
      ticks: { precision: isMoney ? undefined : 0, callback: (value) => tick(value) },
      title: { display: true, text: data.valueLabel, color: muted },
    };
    const categoryAxis = {
      grid: { display: false },
      ticks: { maxRotation: 0, autoSkip: !horizontal, autoSkipPadding: 12, color: horizontal ? text : muted },
    };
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
          borderWidth: isLine ? 2 : 0,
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
        indexAxis: horizontal ? 'y' : 'x',
        interaction: { mode: 'index', intersect: false, axis: horizontal ? 'y' : 'x' },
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
              label: (item) => ` ${item.dataset.label}: ${item.raw === null ? (isMoney ? 'not reported' : 'not counted') : full(item.raw)}`,
            },
          },
        },
        scales: horizontal ? { x: valueAxis, y: categoryAxis } : { x: categoryAxis, y: valueAxis },
      },
    });
  });
})();
