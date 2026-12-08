// Roving-tabindex keyboard navigation for the month grid (CSP forbids inline script).
document.querySelectorAll('[data-calendar]').forEach(function (grid) {
    const days = Array.from(grid.querySelectorAll('.cal-day'));
    if (days.length === 0) return;

    const start = grid.querySelector('.cal-selected') || grid.querySelector('.cal-holiday') || grid.querySelector('.cal-today') || days[0];
    days.forEach(function (d) { d.tabIndex = d === start ? 0 : -1; });

    function focusAt(index) {
        const target = days[Math.max(0, Math.min(days.length - 1, index))];
        days.forEach(function (d) { d.tabIndex = d === target ? 0 : -1; });
        target.focus();
    }

    grid.addEventListener('keydown', function (event) {
        const index = days.indexOf(document.activeElement);
        if (index < 0) return;
        const moves = { ArrowLeft: -1, ArrowRight: 1, ArrowUp: -7, ArrowDown: 7 };
        if (event.key in moves) {
            event.preventDefault();
            focusAt(index + moves[event.key]);
        } else if (event.key === 'Home') {
            event.preventDefault();
            focusAt(0);
        } else if (event.key === 'End') {
            event.preventDefault();
            focusAt(days.length - 1);
        } else if (event.key === ' ' && document.activeElement.tagName === 'A') {
            event.preventDefault();
            document.activeElement.click();
        }
    });
});
