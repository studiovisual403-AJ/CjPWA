(function () {
    'use strict';

    document.querySelectorAll('form[data-ajax-form="true"]').forEach(function (form) {
        const summary = form.querySelector('[data-ajax-validation-summary]');
        let redirecting = false;

        function fieldErrorElement(field) {
            const key = String(field.name || field.id || '').toLowerCase();
            return Array.from(form.querySelectorAll('[data-valmsg-for], [data-auth-error-for]'))
                .find(function (element) {
                    return String(element.dataset.valmsgFor || element.dataset.authErrorFor || '').toLowerCase() === key;
                });
        }

        function clearFieldError(field) {
            const errorElement = fieldErrorElement(field);
            if (errorElement) errorElement.textContent = '';
            field.classList.remove('is-invalid');
            field.removeAttribute('aria-invalid');
        }

        function showFieldError(key, message) {
            const field = Array.from(form.elements).find(function (element) {
                return String(element.name || element.id || '').toLowerCase() === String(key).toLowerCase();
            });
            const errorElement = field && fieldErrorElement(field);
            if (!errorElement) return false;
            errorElement.textContent = message;
            field.classList.add('is-invalid');
            field.setAttribute('aria-invalid', 'true');
            return true;
        }

        function showSummary(message) {
            if (!summary) {
                showToast(message, 'error');
                return;
            }
            summary.textContent = message;
            summary.hidden = false;
            summary.setAttribute('role', 'alert');
            summary.setAttribute('aria-live', 'assertive');
        }

        form.addEventListener('invalid', function (event) {
            if (event.target instanceof HTMLElement) {
                const message = event.target.validationMessage;
                if (!showFieldError(event.target.name || event.target.id, message)) showSummary(message);
            }
        }, true);

        form.addEventListener('input', function (event) {
            if (event.target instanceof HTMLElement) clearFieldError(event.target);
        });

        form.addEventListener('submit', async function (event) {
            event.preventDefault();
            if (form.dataset.ajaxBusy === 'true') return;

            if (summary) {
                summary.textContent = '';
                summary.hidden = true;
            }
            form.querySelectorAll('[data-valmsg-for], [data-auth-error-for]').forEach(function (element) {
                element.textContent = '';
            });
            form.querySelectorAll('.is-invalid').forEach(function (element) {
                element.classList.remove('is-invalid');
                element.removeAttribute('aria-invalid');
            });

            const submitButton = event.submitter || form.querySelector('button[type="submit"]');
            form.dataset.ajaxBusy = 'true';
            setLoading(submitButton, true);

            try {
                const response = await uiFetch(form.action, {
                    method: form.method || 'POST',
                    body: new FormData(form)
                });
                const result = await response.json();

                if (result.redirectUrl) {
                    redirecting = true;
                    window.location.assign(result.redirectUrl);
                    return;
                }

                if (result.success) {
                    if (result.message) showToast(result.message, 'success');
                    return;
                }

                let hasInlineError = false;
                Object.entries(result.errors || {}).forEach(function (entry) {
                    const key = entry[0];
                    const messages = Array.isArray(entry[1]) ? entry[1] : [entry[1]];
                    if (key && messages.length && showFieldError(key, messages[0])) {
                        hasInlineError = true;
                    } else if (messages.length) {
                        showSummary(messages.join(' '));
                        hasInlineError = true;
                    }
                });

                if (!hasInlineError) showSummary(result.message || 'Please review the form and try again.');
            } catch (error) {
                if (!error.uiToastShown) showToast(error.message || 'Unable to submit the form.', 'error');
            } finally {
                if (!redirecting) {
                    form.dataset.ajaxBusy = 'false';
                    setLoading(submitButton, false);
                }
            }
        });
    });
})();
