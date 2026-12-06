(function () {
    'use strict';

    const searchForm = document.getElementById('shopSearchForm');
    const searchInput = document.getElementById('shopSearchInput');
    const filters = document.getElementById('productFilters');
    if (!document.getElementById('productsResults') || !searchForm || !searchInput || !filters) return;

    const categoryInput = document.getElementById('productCategory');
    const searchValue = document.getElementById('productSearchValue');
    let searchTimer;
    let requestId = 0;

    function currentParams() {
        const params = new URLSearchParams(window.location.search);
        const formData = new FormData(filters);
        for (const [key, value] of formData.entries()) {
            if (String(value).trim()) params.set(key, value);
            else params.delete(key);
        }
        if (searchInput.value.trim()) params.set('searchString', searchInput.value.trim());
        else params.delete('searchString');
        params.set('page', '1');
        return params;
    }

    function updateControls(params) {
        categoryInput.value = params.get('category') || '';
        searchValue.value = params.get('searchString') || '';
        searchInput.value = params.get('searchString') || '';
        document.getElementById('productSort').value = params.get('sort') || '';
        document.getElementById('productPageSize').value = params.get('pageSize') || '8';
        document.querySelectorAll('[data-product-category]').forEach(link => {
            link.classList.toggle('active', link.dataset.productCategory === categoryInput.value);
        });
    }

    async function loadResults(params, pushHistory) {
        const id = ++requestId;
        const currentResults = document.getElementById('productsResults');
        if (!currentResults) return;
        const url = new URL('/Shop/Products', window.location.origin);
        url.search = params.toString();
        currentResults.setAttribute('aria-busy', 'true');

        try {
            const response = await uiFetch(url.toString(), { headers: { Accept: 'text/html' } });
            const markup = await response.text();
            if (id !== requestId) return;

            const wrapper = document.createElement('div');
            wrapper.innerHTML = markup;
            const nextResults = wrapper.querySelector('#productsResults');
            if (!nextResults) throw new Error('The product results could not be displayed.');

            currentResults.replaceWith(nextResults);
            if (pushHistory) history.pushState(null, '', url.pathname + url.search);
            updateControls(params);
        } catch (error) {
            if (!error.uiToastShown) showToast(error.message || 'Unable to load products.', 'error');
        } finally {
            if (id === requestId) {
                const activeResults = document.getElementById('productsResults');
                if (activeResults) activeResults.removeAttribute('aria-busy');
            }
        }
    }

    searchForm.addEventListener('submit', event => {
        event.preventDefault();
        clearTimeout(searchTimer);
        loadResults(currentParams(), true);
    });

    searchInput.addEventListener('input', () => {
        clearTimeout(searchTimer);
        searchTimer = setTimeout(() => loadResults(currentParams(), true), 300);
    });

    filters.addEventListener('submit', event => {
        event.preventDefault();
        loadResults(currentParams(), true);
    });

    document.addEventListener('click', event => {
        const categoryLink = event.target.closest('[data-product-category]');
        if (categoryLink) {
            event.preventDefault();
            categoryInput.value = categoryLink.dataset.productCategory || '';
            loadResults(currentParams(), true);
            return;
        }

        const pageLink = event.target.closest('#productsResults a.page-link');
        if (!pageLink || pageLink.closest('.disabled-btn')) return;
        event.preventDefault();
        const url = new URL(pageLink.href, window.location.origin);
        url.searchParams.set('searchString', searchInput.value.trim());
        loadResults(url.searchParams, true);
    });

    window.addEventListener('popstate', () => {
        const params = new URLSearchParams(window.location.search);
        updateControls(params);
        loadResults(params, false);
    });

    updateControls(new URLSearchParams(window.location.search));
})();
