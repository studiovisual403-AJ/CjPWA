(function () {
    'use strict';

    const config = document.getElementById('oaConfig');
    if (!config) return;

    const urls = {
        confirm: config.dataset.confirmUrl,
        cancel: config.dataset.cancelUrl,
        paid: config.dataset.paidUrl,
        notify: config.dataset.notifyUrl,
        approveReturn: config.dataset.approveReturnUrl,
        rejectReturn: config.dataset.rejectReturnUrl
    };

    function statusClass(status) {
        return String(status || '').toLowerCase().replace(/\s+/g, '-');
    }

    function setButtonEnabled(button, enabled) {
        if (!button) return;
        button.disabled = !enabled;
        button.classList.toggle('oa-disabled', !enabled);
    }

    function updateOrderStatus(status) {
        if (!status) return;

        document.querySelectorAll('[data-order-status-badge]').forEach(function (badge) {
            badge.textContent = status;
            Array.from(badge.classList).filter(function (name) {
                return name !== 'oa-status-badge' && name.indexOf('oa-status-') === 0;
            }).forEach(function (name) { badge.classList.remove(name); });
            badge.classList.add('oa-status-' + statusClass(status));
        });

        const pending = status === 'Pending';
        const cancellable = pending || status === 'Confirmed' || status === 'Preparing';
        setButtonEnabled(document.getElementById('oaConfirmButton'), pending);
        setButtonEnabled(document.getElementById('oaCancelButton'), cancellable);
        setButtonEnabled(document.getElementById('oaNotifyButton'), !pending && status !== 'Cancelled');

        const nextStatuses = {
            Confirmed: 'Preparing',
            Preparing: 'In Transit',
            'In Transit': 'Delivered'
        };
        const processForm = document.getElementById('processStatusForm');
        if (processForm) {
            const nextStatus = nextStatuses[status];
            processForm.hidden = !nextStatus;
            if (nextStatus) {
                document.getElementById('processStatusNext').value = nextStatus;
                document.getElementById('processStatusSubmit').textContent = 'Move to ' + nextStatus;
            }
        }

        const returnStatus = document.getElementById('returnStatusValue')?.textContent.trim();
        const returnResolution = document.getElementById('returnResolutionValue')?.textContent.trim();
        const paidSection = document.getElementById('markPaidSection');
        if (paidSection) {
            paidSection.hidden = status !== 'Delivered' ||
                returnStatus === 'Requested' ||
                (returnStatus === 'Approved' && returnResolution === 'Refund');
        }
    }

    function updateReturnStatus(status, result) {
        const returnStatus = document.getElementById('returnStatusValue');
        if (returnStatus) {
            returnStatus.textContent = status;
            returnStatus.className = 'badge ' + (status === 'Approved' ? 'bg-success' : 'bg-danger');
        }

        const resolution = document.getElementById('returnResolutionValue');
        if (resolution && result.resolution) resolution.textContent = result.resolution;

        const response = document.getElementById('returnAdminResponseValue');
        if (response && result.adminResponse) response.textContent = result.adminResponse;

        const badgeClass = status === 'Approved' ? 'bg-success' : 'bg-danger';
        const badgeText = status === 'Approved'
            ? 'Return Approved' + (result.resolution ? ' · ' + result.resolution : '')
            : 'Return Rejected';
        document.querySelectorAll('[data-return-status-badge]').forEach(function (badge) {
            badge.textContent = badgeText;
            badge.className = 'badge oa-status-badge ' + badgeClass;
        });

        document.querySelectorAll('[data-bs-target="#oaApproveReturnModal"], [data-bs-target="#oaRejectReturnModal"]')
            .forEach(function (button) { button.hidden = true; });
        const orderStatus = document.querySelector('[data-order-status-badge]')?.textContent.trim();
        if (orderStatus) updateOrderStatus(orderStatus);
    }

    async function postAction(url, data, button) {
        setLoading(button, true);
        try {
            const response = await uiFetch(url, {
                method: 'POST',
                headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
                body: new URLSearchParams(data).toString()
            });
            const result = await response.json();
            if (result.success) showToast(result.message, 'success');
            else showToast(result.message || 'The action could not be completed.', 'error');
            return result;
        } catch (error) {
            if (!error.uiToastShown) showToast(error.message || 'Something went wrong. Please try again.', 'error');
            return null;
        } finally {
            setLoading(button, false);
        }
    }

    window.confirmOrder = async function (orderId, button) {
        if (!await uiConfirm('Confirm this order? Stock will be deducted from inventory.')) return;
        const result = await postAction(urls.confirm, { orderId: orderId }, button);
        if (result && result.success) updateOrderStatus(result.newStatus);
    };

    window.openCancelModal = function () {
        document.getElementById('oaCancelReason').value = '';
        document.getElementById('oaCancelError').classList.add('d-none');
        bootstrap.Modal.getOrCreateInstance(document.getElementById('oaCancelModal')).show();
    };

    window.submitCancelOrder = async function (orderId) {
        const reasonEl = document.getElementById('oaCancelReason');
        const errorEl = document.getElementById('oaCancelError');
        const submitButton = document.getElementById('oaCancelSubmit');
        const reason = reasonEl.value.trim();

        if (!reason) {
            errorEl.textContent = 'Please enter a cancellation reason.';
            errorEl.classList.remove('d-none');
            return;
        }
        errorEl.classList.add('d-none');

        const result = await postAction(urls.cancel, { orderId: orderId, reason: reason }, submitButton);
        if (result && result.success) {
            updateOrderStatus(result.newStatus || 'Cancelled');
            bootstrap.Modal.getOrCreateInstance(document.getElementById('oaCancelModal')).hide();
        }
    };

    window.markAsPaid = async function (orderId, button) {
        if (!await uiConfirm('Mark this COD order as paid? The order will be set to Completed.')) return;
        const result = await postAction(urls.paid, { orderId: orderId }, button);
        if (result && result.success) {
            updateOrderStatus(result.newStatus);
            const paymentBadge = document.getElementById('paymentStatusBadge');
            if (paymentBadge) {
                paymentBadge.textContent = result.paymentStatus || 'Paid';
                paymentBadge.className = 'badge bg-success text-uppercase';
            }
        }
    };

    window.notifyCustomer = function (orderId, button) {
        postAction(urls.notify, { orderId: orderId }, button);
    };

    const approveReturnForm = document.getElementById('oaApproveReturnForm');
    if (approveReturnForm) {
        approveReturnForm.addEventListener('submit', async function (event) {
            event.preventDefault();
            if (!approveReturnForm.reportValidity()) return;

            const result = await postAction(urls.approveReturn, {
                orderId: approveReturnForm.querySelector('[name="orderId"]').value,
                resolution: approveReturnForm.querySelector('[name="resolution"]').value
            }, approveReturnForm.querySelector('button[type="submit"]'));

            if (result && result.success) {
                updateReturnStatus(result.newStatus, result);
                bootstrap.Modal.getOrCreateInstance(document.getElementById('oaApproveReturnModal')).hide();
            }
        });
    }

    const rejectReturnForm = document.getElementById('oaRejectReturnForm');
    if (rejectReturnForm) {
        rejectReturnForm.addEventListener('submit', async function (event) {
            event.preventDefault();
            if (!rejectReturnForm.reportValidity()) return;

            const result = await postAction(urls.rejectReturn, {
                orderId: rejectReturnForm.querySelector('[name="orderId"]').value,
                reason: rejectReturnForm.querySelector('[name="reason"]').value
            }, rejectReturnForm.querySelector('button[type="submit"]'));

            if (result && result.success) {
                updateReturnStatus(result.newStatus, result);
                bootstrap.Modal.getOrCreateInstance(document.getElementById('oaRejectReturnModal')).hide();
            }
        });
    }

    const processForm = document.getElementById('processStatusForm');
    if (processForm) {
        processForm.addEventListener('submit', async function (event) {
            event.preventDefault();
            if (!processForm.reportValidity()) return;

            const button = processForm.querySelector('button[type="submit"]');
            setLoading(button, true);
            try {
                const response = await uiFetch(processForm.action, {
                    method: 'POST',
                    body: new FormData(processForm)
                });
                const result = await response.json();
                if (!result.success) {
                    showToast(result.message || 'The order status could not be updated.', 'error');
                    return;
                }

                showToast(result.message, 'success');
                updateOrderStatus(result.newStatus);
                const courier = result.courier || processForm.querySelector('[name="courier"]').value;
                const tracking = result.trackingNumber || processForm.querySelector('[name="trackingNumber"]').value;
                const logisticsStatus = document.getElementById('logisticsStatus');
                if (logisticsStatus) {
                    logisticsStatus.className = 'text-success fw-bold';
                    logisticsStatus.innerHTML = '<i class="ti ti-truck me-1"></i>';
                    logisticsStatus.append(document.createTextNode('Dispatched via ' + courier));
                }
                const trackingLine = document.getElementById('trackingLine');
                const trackingValue = document.getElementById('trackingValue');
                if (trackingLine && trackingValue) {
                    trackingValue.textContent = tracking;
                    trackingLine.hidden = !tracking;
                }
            } catch (error) {
                if (!error.uiToastShown) showToast(error.message || 'Unable to update the order.', 'error');
            } finally {
                setLoading(button, false);
            }
        });
    }

    const approveReturnFormForValidation = document.getElementById('oaApproveReturnForm');
    if (approveReturnFormForValidation) {
        approveReturnFormForValidation.querySelectorAll('button[data-bs-dismiss="modal"]').forEach(function (button) {
            button.addEventListener('click', function () {
                approveReturnFormForValidation.reset();
            });
        });
    }
})();
