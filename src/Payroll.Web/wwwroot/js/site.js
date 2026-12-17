// CSP forbids inline handlers, so confirmations are declared with data-confirm and handled here.
document.addEventListener('submit', function (event) {
    const form = event.target;
    const submitter = event.submitter;
    const message = (submitter && submitter.dataset.confirm) || form.dataset.confirm;
    if (message && !window.confirm(message)) {
        event.preventDefault();
    }
});

document.addEventListener('change', function (event) {
    const control = event.target;
    if (control instanceof HTMLSelectElement && control.dataset.autoSubmit) {
        const form = control.form;
        if (!form) {
            return;
        }

        const url = new URL(form.action || window.location.href, window.location.origin);
        url.search = new URLSearchParams(new FormData(form)).toString();
        window.location.assign(url);
    }
});
