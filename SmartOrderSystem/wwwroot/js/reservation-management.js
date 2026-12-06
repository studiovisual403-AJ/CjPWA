(function () {
    'use strict';

    document.addEventListener('submit', async function (event) {
        const form = event.target.closest('form[data-reservation-ajax]');
        if (!form) return;

        event.preventDefault();
        if (!form.reportValidity()) return;

        const button = form.querySelector('button[type="submit"]');
        setLoading(button, true);

        try {
            const response = await uiFetch(form.action, {
                method: form.method || 'POST',
                body: new FormData(form)
            });
            const result = await response.json();
            if (!result.success) {
                showToast(result.message || 'Unable to update the reservation.', 'error');
                return;
            }

            const status = result.newStatus;
            const states = {
                Approved: {
                    label: 'Approved',
                    badge: 'bg-success',
                    text: 'text-success',
                    icon: 'bg-success-subtle text-success',
                    description: 'This reservation has been approved and is ready to convert.'
                },
                Cancelled: {
                    label: 'Cancelled / Rejected',
                    badge: 'bg-secondary',
                    text: 'text-secondary',
                    icon: 'bg-secondary-subtle text-secondary',
                    description: 'This reservation was rejected or cancelled.'
                }
            };
            const state = states[status];
            if (!state) throw new Error('The server returned an unknown reservation status.');

            const badge = document.getElementById('reservationStatusBadge');
            badge.className = 'badge rounded-pill ' + state.badge + ' px-3 py-2';
            badge.innerHTML = '<i class="ti ti-clock me-1"></i>';
            badge.append(document.createTextNode(state.label));

            const statusText = document.getElementById('reservationStatusText');
            statusText.className = 'fw-bold fs-5 ' + state.text;
            statusText.textContent = state.label;
            document.getElementById('reservationStatusDetail').textContent = state.description;
            document.getElementById('reservationStatusDescription').textContent = state.description;

            const icon = document.querySelector('#reservationStatusText')?.closest('.row')?.querySelector('.rounded-circle');
            if (icon) icon.className = 'rounded-circle d-flex align-items-center justify-content-center ' + state.icon;

            document.querySelectorAll('[data-reservation-action]').forEach(function (actionForm) {
                actionForm.hidden = status === 'Approved'
                    ? actionForm.dataset.reservationAction !== 'cancel'
                    : true;
            });
            const expiryPanel = document.getElementById('reservationExpiryPanel');
            if (expiryPanel) expiryPanel.hidden = status !== 'Pending';

            showToast(result.message || 'Reservation status updated.', 'success');
        } catch (error) {
            if (!error.uiToastShown) showToast(error.message || 'Unable to update the reservation.', 'error');
        } finally {
            setLoading(button, false);
        }
    });
})();
