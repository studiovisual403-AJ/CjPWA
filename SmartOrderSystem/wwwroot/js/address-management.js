(function () {
    'use strict';

    document.addEventListener('submit', async function (event) {
        const form = event.target;
        if (!(form instanceof HTMLFormElement) || form.dataset.addressAjax !== 'true') return;

        event.preventDefault();
        if (form.dataset.addressConfirm && !await uiConfirm(form.dataset.addressConfirm)) return;
        if (!form.checkValidity()) {
            form.classList.add('was-validated');
            return;
        }

        const button = event.submitter || form.querySelector('button[type="submit"]');
        setLoading(button, true);

        try {
            const response = await uiFetch(form.action, {
                method: form.method || 'POST',
                body: new FormData(form)
            });
            const markup = await response.text();
            const addressList = document.getElementById('addressListContainer');
            if (!addressList) throw new Error('The address list could not be updated.');

            addressList.innerHTML = markup;
            showToast(form.dataset.addressSuccess || 'Address updated successfully.', 'success');

            if (form.id === 'addressForm') {
                bootstrap.Modal.getOrCreateInstance(document.getElementById('addressModal')).hide();
            }
        } catch (error) {
            if (!error.uiToastShown) showToast(error.message || 'Unable to update the address.', 'error');
        } finally {
            setLoading(button, false);
        }
    });
})();
