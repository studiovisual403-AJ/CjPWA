function initRestockModal() {
    const restockModal = document.getElementById('restockModal');
    const restockForm = document.getElementById('restockForm');

    if (!restockModal || !restockForm) {
        return;
    }

    restockModal.addEventListener('show.bs.modal', function (event) {
        const button = event.relatedTarget;
        const productName = button ? button.getAttribute('data-product-name') : '';
        const productSku = button ? button.getAttribute('data-product-sku') : '';

        const nameElement = document.getElementById('modalProductName');
        const skuElement = document.getElementById('modalProductSku');
        const hiddenSkuInput = document.getElementById('hiddenProductSku');

        if (nameElement) {
            nameElement.textContent = productName;
        }

        if (skuElement) {
            skuElement.textContent = productSku;
        }

        if (hiddenSkuInput) {
            hiddenSkuInput.value = productSku;
        }
    });

    restockForm.addEventListener('submit', async function (event) {
        event.preventDefault();
        if (!restockForm.reportValidity()) return;

        const submitButton = restockForm.querySelector('button[type="submit"]');
        setLoading(submitButton, true);

        try {
            const response = await uiFetch(restockForm.action, {
                method: 'POST',
                body: new FormData(restockForm)
            });
            const result = await response.json();
            if (!result.success) {
                showToast(result.message || 'Stock could not be updated.', 'error');
                return;
            }

            const row = Array.from(document.querySelectorAll('[data-inventory-product]'))
                .find(function (item) { return item.dataset.inventoryProduct === result.sku; });
            const stockCell = row && Array.from(row.querySelectorAll('[data-inventory-size]'))
                .find(function (item) { return item.dataset.inventorySize === String(result.size); });
            if (stockCell) {
                stockCell.textContent = result.quantity;
                stockCell.classList.remove('stock-out', 'stock-low', 'stock-ok');
                stockCell.classList.add(result.quantity === 0 ? 'stock-out' : result.quantity <= 5 ? 'stock-low' : 'stock-ok');
            }

            document.getElementById('inventoryTotalItems').textContent = Number(result.totalItems).toLocaleString('en-PH');
            document.getElementById('inventoryLowStockCount').textContent = result.lowStockCount;
            document.getElementById('inventoryOutOfStockCount').textContent = result.outOfStockCount;
            showToast(result.message, 'success');
            bootstrap.Modal.getOrCreateInstance(restockModal).hide();
            restockForm.reset();
        } catch (error) {
            if (!error.uiToastShown) showToast(error.message || 'Stock could not be updated.', 'error');
        } finally {
            setLoading(submitButton, false);
        }
    });
}

if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', initRestockModal);
} else {
    initRestockModal();
}

window.initRestockModal = initRestockModal;
