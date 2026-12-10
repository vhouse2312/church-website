// Field-change tracker for edit forms (<form data-change-tracker>). No jQuery.
//
// Each tracked field carries data-original-value (added server-side by FieldChangeTrackerTagHelper) and
// optionally data-last-change, data-conflict-value and data-conflict-by. This script:
//   - marks changed fields (.field-changed) with a tooltip "Changed — was: X"
//   - shows "Last changed <date> by <user>" on unchanged fields with audit info
//   - marks conflicts (.field-conflict) with "Saved by <user> at <time>: Y"
//   - keeps an "N unsaved changes" counter, a Reset button and a beforeunload warning.
// Tooltip text is always plain text (html: false); screen readers get the same text via aria-describedby.

const NUMERIC = /^-?\d+(\.\d+)?$/;
let describedById = 0;

function normalize(value) {
  const text = String(value ?? '').replace(/\r\n/g, '\n').trim();
  return NUMERIC.test(text) ? String(Number(text)) : text;
}

function radiosOf(el) {
  return el.form ? [...el.form.querySelectorAll(`input[type="radio"][name="${CSS.escape(el.name)}"]`)] : [el];
}

function readValue(el) {
  if (el.type === 'checkbox') return el.checked ? 'true' : 'false';
  if (el.type === 'radio') return radiosOf(el).find((r) => r.checked)?.value ?? '';
  if (el.tagName === 'SELECT' && el.multiple) return [...el.selectedOptions].map((o) => o.value).join(',');
  return el.value;
}

function writeValue(el, value) {
  if (el.type === 'checkbox') el.checked = value === 'true';
  else if (el.type === 'radio') radiosOf(el).forEach((r) => { r.checked = r.value === value; });
  else if (el.tagName === 'SELECT' && el.multiple) {
    const chosen = new Set(value.split(','));
    [...el.options].forEach((o) => { o.selected = chosen.has(o.value); });
  } else el.value = value;
}

function labelText(input) {
  const label = input.id && input.form?.querySelector(`label[for="${CSS.escape(input.id)}"]`);
  return label ? label.textContent.trim() : input.value;
}

function display(el, value) {
  if (el.type === 'checkbox') return value === 'true' ? 'on' : 'off';
  if (el.type === 'radio') {
    const radio = radiosOf(el).find((r) => r.value === value);
    return radio ? labelText(radio) : '(none)';
  }
  if (el.tagName === 'SELECT') {
    const option = [...el.options].find((o) => o.value === value);
    if (option) return option.text.trim();
  }
  return value === '' ? '(blank)' : value;
}

function styleTarget(el) {
  return el.type === 'checkbox' || el.type === 'radio' ? (el.closest('.form-check') ?? el) : el;
}

function createField(el) {
  const description = document.createElement('span');
  description.className = 'visually-hidden';
  description.id = `fct-desc-${++describedById}`;
  styleTarget(el).append(description);
  const describedBy = el.getAttribute('aria-describedby');
  el.setAttribute('aria-describedby', describedBy ? `${describedBy} ${description.id}` : description.id);

  return {
    el,
    original: el.dataset.originalValue ?? '',
    lastChange: el.dataset.lastChange ?? null,
    conflictValue: el.dataset.conflictValue ?? null,
    conflictBy: el.dataset.conflictBy ?? 'another user',
    description,
    tooltip: null,
    tooltipText: '',
  };
}

function setTooltip(field, text) {
  if (text === field.tooltipText) return;
  field.tooltipText = text;
  field.description.textContent = text;
  const Tooltip = window.bootstrap?.Tooltip;
  if (!Tooltip) return;
  if (!text) {
    field.tooltip?.dispose();
    field.tooltip = null;
    return;
  }
  if (field.tooltip) {
    field.tooltip.setContent({ '.tooltip-inner': text });
  } else {
    field.tooltip = new Tooltip(field.el, { title: text, html: false, trigger: 'hover focus', placement: 'top' });
  }
}

function evaluate(field) {
  const norm = field.el.type === 'color' ? (v) => normalize(v).toLowerCase() : normalize;
  const current = readValue(field.el);
  const changed = norm(current) !== norm(field.original);
  const conflict = field.conflictValue !== null && norm(current) !== norm(field.conflictValue);
  const conflictText = conflict ? `Saved by ${field.conflictBy}: ${display(field.el, field.conflictValue)}` : '';

  let text = '';
  if (conflictText) {
    // After a conflict the "original" is the other user's saved value, so one message says it all.
    text = conflictText;
  } else if (changed) {
    text = `Changed — was: ${display(field.el, field.original)}`;
  } else if (field.lastChange) {
    text = `Last changed ${field.lastChange}`;
  }

  const target = styleTarget(field.el);
  target.classList.toggle('field-changed', changed);
  target.classList.toggle('field-conflict', conflict);
  setTooltip(field, text);
  return changed;
}

function initForm(form) {
  const seenRadioGroups = new Set();
  const fields = [];
  for (const el of form.querySelectorAll('[data-original-value]')) {
    if (el.type === 'radio') {
      if (seenRadioGroups.has(el.name)) continue;
      seenRadioGroups.add(el.name);
    }
    fields.push(createField(el));
  }

  // A chosen file (e.g. a new image) counts as one unsaved change; Reset clears it.
  const fileInputs = [...form.querySelectorAll('input[type="file"]')];

  const counter = form.querySelector('[data-change-count]');
  const reset = form.querySelector('[data-change-reset]');
  let submitting = false;
  let dirty = 0;

  const refresh = () => {
    dirty = fields.reduce((n, f) => n + (evaluate(f) ? 1 : 0), 0);
    dirty += fileInputs.filter((f) => f.files.length > 0).length;
    fileInputs.forEach((f) => f.classList.toggle('field-changed', f.files.length > 0));
    if (counter) {
      counter.textContent = dirty === 0 ? 'No unsaved changes' : `${dirty} unsaved change${dirty === 1 ? '' : 's'}`;
      counter.classList.toggle('has-changes', dirty > 0);
    }
    if (reset) reset.disabled = dirty === 0;
  };

  form.addEventListener('input', refresh);
  form.addEventListener('change', refresh);
  reset?.addEventListener('click', () => {
    fields.forEach((f) => writeValue(f.el, f.original));
    fileInputs.forEach((f) => { f.value = ''; });
    refresh();
    form.dispatchEvent(new Event('change', { bubbles: true })); // let dependent UI (show-when blocks) catch up
  });
  form.addEventListener('submit', (event) => {
    if (!event.defaultPrevented) submitting = true;
  });
  window.addEventListener('beforeunload', (event) => {
    if (!submitting && dirty > 0) {
      event.preventDefault();
      event.returnValue = '';
    }
  });
  window.addEventListener('pageshow', (event) => {
    if (event.persisted) submitting = false;
  });

  refresh();
}

document.querySelectorAll('form[data-change-tracker]').forEach(initForm);
