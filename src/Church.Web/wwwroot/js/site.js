// Site-wide behavior. No jQuery, no inline scripts (strict CSP).

// Double-submit protection: once a POST form is sent, further submits are ignored (double-click, double-tap,
// Enter pressed twice) and its submit buttons are disabled with a spinner.
document.addEventListener('submit', (event) => {
  const form = event.target;
  if (!(form instanceof HTMLFormElement) || form.method.toLowerCase() !== 'post' || event.defaultPrevented) return;
  if (form.dataset.submitting === 'true') {
    event.preventDefault();
    return;
  }
  form.dataset.submitting = 'true';
  const buttons = [...form.querySelectorAll('button[type="submit"], input[type="submit"]')];
  // Defer so the clicked button's name/value is still included in the submission.
  setTimeout(() => {
    for (const button of buttons) {
      button.disabled = true;
      if (button.tagName === 'BUTTON' && !button.querySelector('.spinner-border')) {
        const spinner = document.createElement('span');
        spinner.className = 'spinner-border spinner-border-sm ms-2';
        spinner.setAttribute('aria-hidden', 'true');
        button.append(spinner);
      }
    }
  }, 0);
});

// Re-enable buttons when the page is restored from the back/forward cache.
window.addEventListener('pageshow', (event) => {
  if (!event.persisted) return;
  document.querySelectorAll('form[data-submitting]').forEach((form) => { delete form.dataset.submitting; });
  document.querySelectorAll('form button[disabled], form input[type="submit"][disabled]').forEach((button) => {
    if (button.matches('[data-change-reset]')) return;
    button.disabled = false;
    button.querySelector('.spinner-border')?.remove();
  });
});

// Confirm destructive actions: <button data-confirm="Are you sure?">.
document.addEventListener('click', (event) => {
  const trigger = event.target instanceof Element ? event.target.closest('[data-confirm]') : null;
  if (trigger && !window.confirm(trigger.getAttribute('data-confirm'))) {
    event.preventDefault();
  }
});

// Show a block only while another field has a value: data-show-when="Input_AllDay:false" or
// "Input_Recurrence:!0" (anything but 0). Hidden blocks keep their values; the server decides what applies.
function fieldValue(field) {
  return field.type === 'checkbox' ? String(field.checked) : field.value;
}

function updateShowWhen() {
  document.querySelectorAll('[data-show-when]').forEach((block) => {
    const [id, expected] = block.getAttribute('data-show-when').split(':');
    const field = document.getElementById(id);
    if (!field) return;
    const value = fieldValue(field);
    const show = expected.startsWith('!') ? value !== expected.slice(1) : value === expected;
    block.classList.toggle('d-none', !show);
  });
}

document.addEventListener('change', updateShowWhen);
updateShowWhen();

// Print buttons: <button data-print>.
document.addEventListener('click', (event) => {
  if (event.target instanceof Element && event.target.closest('[data-print]')) {
    window.print();
  }
});

// Photos that fail to load (removed meanwhile) disappear, showing what is underneath: <img data-hide-on-error>.
document.addEventListener('error', (event) => {
  if (event.target instanceof HTMLImageElement && event.target.hasAttribute('data-hide-on-error')) {
    event.target.remove();
  }
}, true);

document.querySelectorAll('img[data-hide-on-error]').forEach((img) => {
  if (img.complete && img.naturalWidth === 0) img.remove();
});

// "Show more photos" toggle: swap its label when the extra photos open or close.
document.querySelectorAll('[data-gallery-toggle]').forEach((button) => {
  const target = document.querySelector(button.getAttribute('data-bs-target'));
  if (!target) return;
  target.addEventListener('shown.bs.collapse', () => { button.textContent = button.dataset.lessLabel; });
  target.addEventListener('hidden.bs.collapse', () => { button.textContent = button.dataset.moreLabel; });
});

// Multi-file uploads: <input type="file" multiple data-max-files data-max-bytes>. Warns before
// sending more than the server accepts (the shared host rejects big requests with a bare error page).
document.querySelectorAll('input[type="file"][data-max-bytes]').forEach((input) => {
  const summary = input.form?.querySelector('[data-upload-summary]');
  const check = () => {
    const files = [...input.files];
    const total = files.reduce((sum, f) => sum + f.size, 0);
    const maxFiles = Number(input.dataset.maxFiles || Infinity);
    const maxBytes = Number(input.dataset.maxBytes);
    const mb = (bytes) => `${(bytes / 1048576).toFixed(1)} MB`;
    let error = '';
    if (files.length > maxFiles) error = `You chose ${files.length} photos. Upload up to ${maxFiles} at a time.`;
    else if (total > maxBytes) error = `These photos add up to ${mb(total)}. Choose fewer so they come to ${mb(maxBytes)} or less.`;
    input.setCustomValidity(error);
    input.classList.toggle('is-invalid', error !== '');
    if (summary) {
      summary.textContent = error || (files.length ? `${files.length} ${files.length === 1 ? 'photo' : 'photos'} chosen (${mb(total)}).` : '');
      summary.classList.toggle('text-danger', error !== '');
    }
  };
  input.addEventListener('change', check);
  input.form?.addEventListener('submit', (event) => {
    check();
    if (!input.checkValidity()) {
      event.preventDefault();
      input.focus();
    }
  });
  // The change tracker's Reset button clears the file list without a change event.
  input.form?.querySelector('[data-change-reset]')?.addEventListener('click', () => setTimeout(check, 0));
});

// Printing shows everything: groups marked <details data-print-open> open before the print dialog.
window.addEventListener('beforeprint', () => {
  document.querySelectorAll('details[data-print-open]').forEach((details) => { details.open = true; });
});
