// CSP forbids inline handlers, so confirmations are declared with data-confirm and handled here.
document.addEventListener('submit', function (event) {
    const form = event.target;
    const submitter = event.submitter;
    const message = (submitter && submitter.dataset.confirm) || form.dataset.confirm;
    if (message && !window.confirm(message)) {
        event.preventDefault();
    }
});
