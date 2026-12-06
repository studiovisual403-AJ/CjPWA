(function () {
    'use strict';

    let sortableInstance = null;

    function galleryElement() {
        return document.getElementById('miImageList');
    }

    function showPreview(inputElement) {
        if (!inputElement || !inputElement.files || inputElement.files.length === 0) return;

        const file = inputElement.files[0];
        const allowedTypes = ['image/jpeg', 'image/png', 'image/webp'];
        if (!allowedTypes.includes(file.type)) {
            showToast(file.name + ' is not a supported image format.', 'warning');
            inputElement.value = '';
            return;
        }
        if (file.size > 5 * 1024 * 1024) {
            showToast(file.name + ' exceeds the maximum size of 5MB.', 'warning');
            inputElement.value = '';
            return;
        }

        const reader = new FileReader();
        reader.onload = function (event) {
            const dropzone = inputElement.closest('.mi-dropzone');
            const preview = dropzone && dropzone.querySelector('#mi-image-preview');
            const placeholder = dropzone && dropzone.querySelector('#mi-upload-placeholder');
            const fileName = dropzone && dropzone.querySelector('#mi-file-name-display');
            const actions = dropzone && dropzone.querySelector('#mi-image-actions');
            if (preview) {
                preview.src = event.target.result;
                preview.style.display = 'block';
            }
            if (placeholder) placeholder.style.display = 'none';
            if (fileName) {
                fileName.textContent = file.name;
                fileName.style.display = 'block';
            }
            if (actions) actions.style.display = 'flex';
        };
        reader.readAsDataURL(file);
    }

    async function refreshGallery() {
        const currentGallery = galleryElement();
        if (!currentGallery) return;

        const response = await uiFetch(currentGallery.dataset.galleryUrl, {
            headers: { Accept: 'text/html' }
        });
        const page = new DOMParser().parseFromString(await response.text(), 'text/html');
        const updatedGallery = page.getElementById('miImageList');
        const updatedSummary = page.querySelector('.mi-product-thumb');
        if (!updatedGallery) throw new Error('The updated product image gallery could not be loaded.');

        currentGallery.innerHTML = updatedGallery.innerHTML;
        const currentSummary = document.querySelector('.mi-product-thumb');
        if (currentSummary && updatedSummary) currentSummary.innerHTML = updatedSummary.innerHTML;
        const currentCount = document.getElementById('miImageCount');
        const updatedCount = page.getElementById('miImageCount');
        if (currentCount && updatedCount) currentCount.textContent = updatedCount.textContent;
        initSortable();
    }

    async function postMutation(url, body, message) {
        const response = await uiFetch(url, { method: 'POST', body: body });
        let result = {};
        if (response.headers.get('content-type')?.includes('application/json')) result = await response.json();
        if (result.success === false) throw new Error(result.message || message);
        await refreshGallery();
        showToast(result.message || message, 'success');
    }

    function initSortable() {
        const list = galleryElement();
        if (!list || typeof Sortable === 'undefined') return;
        if (sortableInstance) sortableInstance.destroy();
        sortableInstance = new Sortable(list, {
            animation: 150,
            handle: '.mi-drag-handle',
            onEnd: async function () {
                const orderedImageIds = Array.from(list.querySelectorAll('.mi-image-card-item'))
                    .map(function (card) { return Number(card.dataset.imageId); });
                try {
                    const response = await uiFetch('/Product/ReorderImages', {
                        method: 'POST',
                        headers: { 'Content-Type': 'application/json' },
                        body: JSON.stringify({
                            shoeId: Number(list.dataset.shoeId),
                            orderedImageIds: orderedImageIds
                        })
                    });
                    const result = await response.json();
                    if (!result.success) throw new Error(result.message || 'Image order could not be saved.');
                    showToast(result.message || 'Image order saved.', 'success');
                } catch (error) {
                    if (!error.uiToastShown) showToast(error.message || 'Image order could not be saved.', 'error');
                    await refreshGallery();
                }
            }
        });
    }

    window.miOpenUploadModal = function () {
        const modal = document.getElementById('miUploadModal');
        if (modal) modal.style.display = 'flex';
    };

    window.miCloseUploadModal = function () {
        const modal = document.getElementById('miUploadModal');
        if (modal) modal.style.display = 'none';
        const form = modal && modal.querySelector('form');
        if (form) form.reset();
        const preview = document.getElementById('mi-image-preview');
        const placeholder = document.getElementById('mi-upload-placeholder');
        const fileName = document.getElementById('mi-file-name-display');
        const actions = document.getElementById('mi-image-actions');
        if (preview) {
            preview.src = '';
            preview.style.display = 'none';
        }
        if (placeholder) placeholder.style.display = 'block';
        if (fileName) fileName.style.display = 'none';
        if (actions) actions.style.display = 'none';
    };

    window.miChangeImage = function (event) {
        if (event) {
            event.preventDefault();
            event.stopPropagation();
        }
        document.getElementById('miFileInputModal')?.click();
    };

    window.miRemoveImage = function (event) {
        if (event) {
            event.preventDefault();
            event.stopPropagation();
        }
        window.miCloseUploadModal();
    };

    window.saveFileName = async function (imageId, newFileName) {
        try {
            const body = new URLSearchParams({ imageId: imageId, newFileName: newFileName });
            const response = await uiFetch('/Product/UpdateImageName', {
                method: 'POST',
                headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
                body: body.toString()
            });
            const result = await response.json();
            if (!result.success) throw new Error(result.message || 'Unable to update the filename.');
            showToast('Filename updated.', 'success');
        } catch (error) {
            if (!error.uiToastShown) showToast(error.message || 'Unable to update the filename.', 'error');
        }
    };

    document.addEventListener('change', function (event) {
        if (event.target.id === 'miFileInputModal') showPreview(event.target);

        const radio = event.target.closest('.mi-set-cover-btn');
        if (radio) {
            const body = new URLSearchParams({
                imageId: radio.dataset.imageId,
                shoeId: radio.dataset.shoeId
            });
            postMutation('/Product/SetAsCover', body.toString(), 'Cover image updated successfully.')
                .catch(function (error) {
                    if (!error.uiToastShown) showToast(error.message || 'Cover image could not be updated.', 'error');
                });
        }

        const replaceInput = event.target.closest('.mi-replace-input');
        if (replaceInput && replaceInput.files.length) {
            const file = replaceInput.files[0];
            if (!['image/jpeg', 'image/png', 'image/webp'].includes(file.type) || file.size > 5 * 1024 * 1024) {
                showToast('Choose a JPG, PNG, or WEBP image under 5MB.', 'warning');
                replaceInput.value = '';
                return;
            }
            const body = new FormData();
            body.append('imageId', replaceInput.dataset.imageId);
            body.append('imageFile', file);
            postMutation('/Product/ReplaceImage', body, 'Product image replaced successfully.')
                .catch(function (error) {
                    if (!error.uiToastShown) showToast(error.message || 'Product image could not be replaced.', 'error');
                });
        }
    });

    document.addEventListener('click', async function (event) {
        const replaceButton = event.target.closest('.replace-btn');
        if (replaceButton) {
            document.getElementById('replace-' + replaceButton.dataset.imageId)?.click();
            return;
        }

        const deleteButton = event.target.closest('.mi-delete-btn');
        if (!deleteButton || !await uiConfirm('Delete this image? This cannot be undone.')) return;

        const body = new URLSearchParams({ imageId: deleteButton.dataset.imageId });
        postMutation('/Product/DeleteImage', body.toString(), 'Image deleted successfully.')
            .catch(function (error) {
                if (!error.uiToastShown) showToast(error.message || 'Image could not be deleted.', 'error');
            });
    });

    const uploadForm = document.querySelector('#miUploadModal form');
    const dropzone = document.getElementById('miDropzoneModal');
    const uploadInput = document.getElementById('miFileInputModal');
    if (dropzone && uploadInput) {
        dropzone.addEventListener('click', function (event) {
            if (event.target.closest('button')) return;
            uploadInput.click();
        });
        uploadInput.addEventListener('click', function (event) {
            event.stopPropagation();
        });
    }

    if (uploadForm) {
        uploadForm.addEventListener('submit', async function (event) {
            event.preventDefault();
            const input = document.getElementById('miFileInputModal');
            if (!input.files.length) {
                showToast('Please select at least one image to upload.', 'warning');
                return;
            }

            const button = uploadForm.querySelector('button[type="submit"]');
            setLoading(button, true);
            try {
                const response = await uiFetch(uploadForm.action, {
                    method: 'POST',
                    body: new FormData(uploadForm)
                });
                const result = await response.json();
                if (!result.success) throw new Error(result.message || 'Product images could not be uploaded.');
                await refreshGallery();
                showToast(result.message || 'Product images uploaded successfully.', 'success');
                window.miCloseUploadModal();
            } catch (error) {
                if (!error.uiToastShown) showToast(error.message || 'Product images could not be uploaded.', 'error');
            } finally {
                setLoading(button, false);
            }
        });
    }

    initSortable();
})();
