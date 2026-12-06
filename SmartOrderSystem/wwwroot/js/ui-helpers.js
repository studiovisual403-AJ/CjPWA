(function () {
    'use strict';

    const toastRegion = document.getElementById('uiToastRegion');

    window.showToast = function (message, type) {
        if (!toastRegion) return;

        const toast = document.createElement('div');
        const typeClass = {
            success: 'text-bg-success',
            error: 'text-bg-danger',
            warning: 'text-bg-warning',
            info: 'text-bg-info'
        }[type] || 'text-bg-success';

        toast.className = 'toast align-items-center border-0 ' + typeClass;
        toast.setAttribute('role', type === 'error' ? 'alert' : 'status');
        toast.setAttribute('aria-live', type === 'error' ? 'assertive' : 'polite');
        toast.setAttribute('aria-atomic', 'true');
        const closeClass = type === 'warning' || type === 'info' ? 'btn-close' : 'btn-close btn-close-white';
        toast.innerHTML =
            '<div class="d-flex"><div class="toast-body"></div>' +
            '<button type="button" class="' + closeClass + ' me-2 m-auto" data-bs-dismiss="toast" aria-label="Close"></button></div>';
        toast.querySelector('.toast-body').textContent = String(message || '');
        toastRegion.appendChild(toast);

        if (window.bootstrap && bootstrap.Toast) {
            bootstrap.Toast.getOrCreateInstance(toast, { delay: 4000 }).show();
        } else {
            toast.classList.add('show');
            window.setTimeout(function () {
                toast.remove();
            }, 4000);
        }

        toast.addEventListener('hidden.bs.toast', function () {
            toast.remove();
        }, { once: true });
    };

    window.setLoading = function (button, isLoading) {
        if (!button) return;

        if (isLoading) {
            if (!button.dataset.uiOriginalHtml) {
                button.dataset.uiOriginalHtml = button.innerHTML;
            }
            button.disabled = true;
            button.setAttribute('aria-busy', 'true');
            button.innerHTML =
                '<span class="spinner-border spinner-border-sm me-1" role="status" aria-hidden="true"></span>Loading...';
            return;
        }

        button.disabled = false;
        button.removeAttribute('aria-busy');
        if (button.dataset.uiOriginalHtml) {
            button.innerHTML = button.dataset.uiOriginalHtml;
            delete button.dataset.uiOriginalHtml;
        }
    };

    window.uiFetch = async function (resource, options) {
        options = options || {};
        const headers = new Headers(options.headers || {});
        const method = String(options.method || 'GET').toUpperCase();
        headers.set('X-Requested-With', 'XMLHttpRequest');

        if (method !== 'GET' && method !== 'HEAD' && !headers.has('RequestVerificationToken')) {
            const tokenInput = document.querySelector('input[name="__RequestVerificationToken"]');
            let token = tokenInput ? tokenInput.value : '';
            if (!token && options.body instanceof FormData) {
                token = options.body.get('__RequestVerificationToken') || '';
            }
            if (token) {
                headers.set('RequestVerificationToken', token);
            } else {
                const error = new Error('The security token is missing. Refresh the page and try again.');
                error.uiToastShown = true;
                window.showToast(error.message, 'error');
                throw error;
            }
        }

        try {
            const response = await fetch(resource, Object.assign({}, options, { headers: headers }));
            const responseUrl = new URL(response.url || resource, window.location.href);
            const requestPath = new URL(resource, window.location.href).pathname;

            if (response.status === 401 && /\/(?:admin)?account\//i.test(requestPath)) {
                window.location.assign(/\/adminaccount\//i.test(requestPath) ? '/AdminAccount/Login' : '/Account/Login');
                const error = new Error('Your session has expired. Please sign in again.');
                error.uiToastShown = true;
                throw error;
            }

            if (response.redirected && /\/(?:admin)?account\/login\/?$/i.test(responseUrl.pathname)) {
                window.location.assign(response.url);
                const error = new Error('Your session has expired. Please sign in again.');
                error.uiToastShown = true;
                throw error;
            }

            if (!response.ok) {
                let message = '';
                try {
                    const body = await response.clone().json();
                    message = body.message || body.detail || body.title || '';
                } catch (error) {
                    message = '';
                }

                const error = new Error(message || 'Request failed. Please try again.');
                error.uiToastShown = true;
                window.showToast(error.message, 'error');
                throw error;
            }

            return response;
        } catch (error) {
            if (!error.uiToastShown) {
                error.uiToastShown = true;
                window.showToast('Unable to connect. Please check your connection and try again.', 'error');
            }
            throw error;
        }
    };

    window.uiConfirm = function (message) {
        const modalElement = document.getElementById('uiConfirmModal');
        if (!modalElement || !window.bootstrap || !bootstrap.Modal) {
            return Promise.resolve(true);
        }

        const modal = bootstrap.Modal.getOrCreateInstance(modalElement);
        const messageElement = modalElement.querySelector('[data-ui-confirm-message]');
        const confirmButton = modalElement.querySelector('[data-ui-confirm-accept]');
        let accepted = false;

        messageElement.textContent = message || 'Are you sure you want to continue?';

        return new Promise(function (resolve) {
            modalElement.addEventListener('hidden.bs.modal', function () {
                resolve(accepted);
            }, { once: true });
            modalElement.addEventListener('shown.bs.modal', function () {
                confirmButton.focus();
            }, { once: true });
            confirmButton.onclick = function () {
                accepted = true;
                modal.hide();
            };
            modal.show();
        });
    };

    document.addEventListener('submit', function (event) {
        const form = event.target;
        if (!(form instanceof HTMLFormElement) || !form.dataset.uiConfirm) return;

        if (form.dataset.uiConfirmApproved === 'true') {
            delete form.dataset.uiConfirmApproved;
            if (form.dataset.uiLoadingSubmit === 'true' && event.submitter) {
                window.setLoading(event.submitter, true);
            }
            return;
        }

        event.preventDefault();
        const submitter = event.submitter;
        window.uiConfirm(form.dataset.uiConfirm).then(function (accepted) {
            if (!accepted) return;
            form.dataset.uiConfirmApproved = 'true';
            if (submitter && submitter.isConnected) {
                form.requestSubmit(submitter);
            } else {
                form.requestSubmit();
            }
        });
    });
})();
