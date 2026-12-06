(function () {
    'use strict';

    const timers = new WeakMap();
    const requests = new WeakMap();
    const forms = function () {
        return Array.from(document.querySelectorAll('form[data-admin-list-form]'));
    };
    if (!forms().length) return;

    function resultsFor(form) {
        return document.querySelector(form.dataset.resultsTarget);
    }

    function pageKey(form) {
        return form.dataset.adminPageKey || 'page';
    }

    function paramsFromForm(form, resetPage) {
        const params = new URLSearchParams(new FormData(form));
        if (resetPage) params.set(pageKey(form), '1');
        return params;
    }

    function syncForm(form, params) {
        Array.from(form.elements).forEach(function (element) {
            if (!element.name) return;
            if (element.type === 'checkbox' || element.type === 'radio') {
                element.checked = params.getAll(element.name).includes(element.value);
            } else {
                element.value = params.get(element.name) || '';
            }
        });
    }

    async function load(form, params, updateHistory) {
        const results = resultsFor(form);
        if (!results) return;

        const requestId = {};
        requests.set(form, requestId);
        const url = new URL(form.action, window.location.href);
        url.search = params.toString();
        results.setAttribute('aria-busy', 'true');

        try {
            const response = await uiFetch(url.toString(), { headers: { Accept: 'text/html' } });
            const markup = await response.text();
            if (requests.get(form) !== requestId) return;

            results.innerHTML = markup;
            if (updateHistory) {
                window.history.pushState({ adminList: true }, '', url.pathname + url.search);
            }
        } catch (error) {
            if (!error.uiToastShown) showToast(error.message || 'Unable to load the list.', 'error');
        } finally {
            if (requests.get(form) === requestId) results.removeAttribute('aria-busy');
        }
    }

    function submitFilter(form) {
        load(form, paramsFromForm(form, true), true);
    }

    document.addEventListener('submit', function (event) {
        const form = event.target.closest('form[data-admin-list-form]');
        if (!form) return;
        event.preventDefault();
        clearTimeout(timers.get(form));
        submitFilter(form);
    });

    document.addEventListener('input', function (event) {
        const form = event.target.closest('form[data-admin-list-form]');
        if (!form || !form.dataset.adminSearchName || event.target.name !== form.dataset.adminSearchName) return;
        clearTimeout(timers.get(form));
        timers.set(form, window.setTimeout(function () { submitFilter(form); }, 300));
    });

    document.addEventListener('change', function (event) {
        const form = event.target.closest('form[data-admin-list-form]');
        if (!form || event.target.name === form.dataset.adminSearchName) return;
        if (event.target.form !== form) return;
        clearTimeout(timers.get(form));
        submitFilter(form);
    });

    document.addEventListener('click', function (event) {
        const link = event.target.closest('[data-admin-page]');
        if (!link || link.closest('[aria-busy="true"]')) return;

        const results = link.closest('[data-admin-results]');
        const form = results && forms().find(function (item) { return results === resultsFor(item); });
        if (!form || link.classList.contains('disabled')) return;

        event.preventDefault();
        clearTimeout(timers.get(form));
        const url = new URL(link.href, window.location.href);
        const formParams = paramsFromForm(form, false);
        formParams.forEach(function (value, key) {
            if (key !== pageKey(form) && value.trim()) url.searchParams.set(key, value);
        });
        load(form, url.searchParams, true);
    });

    window.addEventListener('popstate', function () {
        forms().forEach(function (form) {
            const params = new URLSearchParams(window.location.search);
            syncForm(form, params);
            load(form, params, false);
        });
    });

    window.addEventListener('pageshow', function (event) {
        if (!event.persisted) return;
        forms().forEach(function (form) {
            load(form, new URLSearchParams(window.location.search), false);
        });
    });
})();
