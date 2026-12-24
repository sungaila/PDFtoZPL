let controller;
let root;
let incoming;
let imageUrl;
let imageVersion = 0;

// The browser can deliver a file before Blazor has attached the input.
function acceptFile(file) {
    incoming = file;
    if (!root && globalThis.Blazor?.navigateTo && location.pathname !== new URL(document.baseURI).pathname)
        Blazor.navigateTo(document.baseURI);
    deliverFile();
}

function deliverFile() {
    const input = root?.querySelector('#fileUpload');
    if (!incoming || !input) return;
    const transfer = new DataTransfer();
    transfer.items.add(incoming);
    incoming = null;
    input.files = transfer.files;
    input.dispatchEvent(new Event('change', { bubbles: true }));
}

globalThis.launchQueue?.setConsumer(async ({ files }) => {
    try {
        if (files.length) acceptFile(await files[0].getFile());
    } catch (error) {
        console.warn('Could not open the file passed to the app.', error);
    }
});

if ('serviceWorker' in navigator) {
    const share = new URL(location.href).searchParams.get('shared');
    navigator.serviceWorker.addEventListener('message', ({ data }) => {
        if (data?.type === 'shared-file' && share && data.id === share) {
            const url = new URL(location.href);
            url.searchParams.delete('shared');
            history.replaceState(history.state, '', url);
            if (data.file) acceptFile(data.file);
        }
        if (data?.type === 'offline-ready' && root)
            root.querySelector('[data-offline]').hidden = false;
    });
    if (share) {
        try {
            // The share target's worker is already active when it redirects to this URL.
            const registration = await navigator.serviceWorker.getRegistration();
            registration?.active?.postMessage({ type: 'receive-webshare', id: share });
        } catch (error) {
            console.warn('Could not receive the shared file.', error);
        }
    }
}

export function connect(host) {
    root = host;
    controller = new AbortController();
    const { signal } = controller;

    if ('serviceWorker' in navigator)
        navigator.serviceWorker.ready
            .then(registration => {
                if (!signal.aborted) registration.active?.postMessage({ type: 'check-offline' });
            })
            .catch(error => console.warn('Could not check offline availability.', error));

    setupHelp(host, signal);
    host.addEventListener('invalid', event => {
        const panel = event.target.closest('details');
        if (panel) panel.open = true;
    }, { capture: true, signal });
    deliverFile();
}

export function disconnect() {
    controller?.abort();
    root = null;
    clearImage();
}

export function showInvalidField(host) {
    const invalid = host.querySelector('.invalid');
    if (!invalid) return;
    const panel = invalid.closest('details');
    if (panel) panel.open = true;
    invalid.focus();
}

function setupHelp(host, signal) {
    let button;
    let tip;
    let pinned = false;

    function hide() {
        if (!button) return;
        button.setAttribute('aria-expanded', 'false');
        tip.hidden = true;
        button = tip = null;
        pinned = false;
    }

    function position() {
        if (!button) return;
        const rect = button.getBoundingClientRect();
        if (!rect.height || rect.bottom < 0 || rect.top > innerHeight) return hide();
        const left = rect.left + (rect.width - tip.offsetWidth) / 2;
        tip.style.left = Math.max(8, Math.min(left, innerWidth - tip.offsetWidth - 8)) + 'px';
        const top = rect.top - tip.offsetHeight;
        tip.style.top = (top < 8 ? rect.bottom : top) + 'px';
    }

    function show(target) {
        if (target !== button) hide();
        button = target;
        tip = button.nextElementSibling;
        tip.hidden = false;
        button.setAttribute('aria-expanded', 'true');
        position();
    }

    host.addEventListener('pointerover', event => {
        const target = event.target.closest('.help-button');
        if (target && event.pointerType === 'mouse' && !pinned) show(target);
    }, { signal });
    host.addEventListener('pointerout', event => {
        if (button && !pinned && !button.parentElement.contains(event.relatedTarget)) hide();
    }, { signal });
    host.addEventListener('click', event => {
        const target = event.target.closest('.help-button');
        if (!target) return;
        if (target === button && pinned) return hide();
        if (event.detail === 0)
            target.scrollIntoView({ block: 'nearest', behavior: 'instant' });
        show(target);
        pinned = true;
    }, { signal });
    function dismissOutside(event) {
        if (button && !button.parentElement.contains(event.target)) hide();
    }
    document.addEventListener('pointerdown', dismissOutside, { signal });
    document.addEventListener('focusin', dismissOutside, { signal });
    document.addEventListener('keydown', event => {
        if (event.key === 'Escape') hide();
    }, { signal });
    window.addEventListener('resize', position, { signal });
    window.addEventListener('scroll', position, { signal, capture: true });
}

export function nextPaint() {
    return new Promise(resolve => {
        if (document.hidden) return resolve();
        requestAnimationFrame(() => setTimeout(resolve, 0));
    });
}

export function clearImage() {
    ++imageVersion;
    if (imageUrl) URL.revokeObjectURL(imageUrl);
    imageUrl = null;
}

export async function setImage(stream) {
    const version = imageVersion;
    const bytes = await stream.arrayBuffer();
    if (version !== imageVersion) return null;
    imageUrl = URL.createObjectURL(new Blob([bytes], { type: 'image/png' }));
    return imageUrl;
}

export function copyText(text) {
    return navigator.clipboard.writeText(text);
}

export function downloadText(name, text) {
    const url = URL.createObjectURL(new Blob([text], { type: 'text/plain;charset=utf-8' }));
    const link = document.createElement('a');
    link.href = url;
    link.download = name;
    link.click();
    setTimeout(() => URL.revokeObjectURL(url), 1000);
}

export function canShareText() {
    return navigator.canShare?.({ text: 'ZPL' }) ?? false;
}

export async function shareText(text) {
    const data = { text };
    if (!navigator.canShare?.(data)) throw new Error('ZPL sharing is unavailable.');
    try {
        await navigator.share(data);
    } catch (error) {
        if (error.name !== 'AbortError') throw error;
    }
}

export async function reveal(preview, title, url) {
    const img = preview.querySelector('img');
    if (img) {
        try {
            await img.decode();
        } catch (error) {
            if (img.isConnected && url === imageUrl) throw error;
            return;
        }
        if (!img.isConnected || url !== imageUrl) return;
    }
    if (!root?.contains(preview)) return;

    const settings = root.querySelector('.settings');
    const rect = preview.getBoundingClientRect();
    const stacked = rect.top >= settings.getBoundingClientRect().bottom;
    const scroll = rect.bottom < 0 || (stacked && (rect.top < 0 || title.getBoundingClientRect().bottom > innerHeight));
    if (scroll || document.activeElement === document.body)
        title.focus({ preventScroll: true });
    if (scroll) {
        preview.scrollIntoView({
            block: 'start',
            behavior: matchMedia('(prefers-reduced-motion: reduce)').matches ? 'instant' : 'smooth'
        });
    }
}
