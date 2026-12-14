// Site-wide behavior. No jQuery, no inline scripts (strict CSP).

// Disable submit buttons and show a spinner once a POST form is submitted (prevents double-submits).
document.addEventListener('submit', (event) => {
  const form = event.target;
  if (!(form instanceof HTMLFormElement) || form.method.toLowerCase() !== 'post' || event.defaultPrevented) return;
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
