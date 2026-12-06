(function () {
    'use strict';

    const cards = document.getElementById('dashboardKpis');
    if (!cards) return;

    const refreshMilliseconds = 60000;
    let timer = null;
    let loading = false;

    async function refresh() {
        if (document.hidden || loading) return;
        loading = true;
        cards.setAttribute('aria-busy', 'true');
        try {
            const response = await uiFetch(cards.dataset.summaryUrl, {
                headers: { Accept: 'application/json' }
            });
            const summary = await response.json();
            document.getElementById('dashboardActiveReservations').textContent = summary.activeReservations;
            document.getElementById('dashboardOutOfStock').textContent = summary.outOfStockCount;
            document.getElementById('dashboardMonthlySales').textContent =
                '₱' + Number(summary.totalMonthlySales).toLocaleString('en-PH', { maximumFractionDigits: 0 });
            document.getElementById('dashboardSalesMonth').textContent = summary.salesMonth;
            document.getElementById('dashboardTotalProducts').textContent = summary.totalProducts;
        } catch (error) {
            if (!error.uiToastShown) showToast(error.message || 'Dashboard metrics could not be refreshed.', 'error');
        } finally {
            loading = false;
            cards.removeAttribute('aria-busy');
        }
    }

    function startPolling() {
        if (timer || document.hidden) return;
        timer = window.setInterval(refresh, refreshMilliseconds);
    }

    function stopPolling() {
        if (!timer) return;
        window.clearInterval(timer);
        timer = null;
    }

    document.addEventListener('visibilitychange', function () {
        if (document.hidden) {
            stopPolling();
        } else {
            refresh();
            startPolling();
        }
    });

    refresh();
    startPolling();
})();
