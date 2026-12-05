// What the editor needs of the browser, used by EditorInterop.cs

export function createObjectUrl(bytes, type) {
    return URL.createObjectURL(new Blob([bytes], { type }));
}

export function revokeObjectUrl(url) {
    URL.revokeObjectURL(url);
}

export function download(fileName, text) {
    const url = URL.createObjectURL(new Blob([text], { type: 'application/json' }));
    const link = document.createElement('a');
    link.href = url;
    link.download = fileName;
    document.body.appendChild(link);
    link.click();
    link.remove();
    setTimeout(() => URL.revokeObjectURL(url), 1000);
}

function isTyping() {
    const element = document.activeElement;
    return !!element && (element.isContentEditable || ['INPUT', 'TEXTAREA', 'SELECT'].includes(element.tagName));
}

// Text pasted anywhere but into an input is opened
export function attachPaste(target) {
    const onPaste = e => {
        if (isTyping()) return;

        const text = e.clipboardData?.getData('text/plain');
        if (!text) return;

        e.preventDefault();
        target.invokeMethodAsync('Paste', text);
    };

    document.addEventListener('paste', onPaste);
    return { dispose: () => document.removeEventListener('paste', onPaste) };
}

// The wheel zooms, dragging with the middle button or with space held pans. Positions are in px of the view,
// changes are sent once per frame, so .NET draws no more often than the screen.
export function attachView(element, target) {
    let space = false;
    let pan = null;
    let suppressClick = false;
    let frame = 0;
    let zoom = null;
    let move = { x: 0, y: 0 };
    let pointer = null;

    const toView = e => {
        const bounds = element.getBoundingClientRect();
        return { x: e.clientX - bounds.left, y: e.clientY - bounds.top };
    };

    const flush = () => {
        frame = 0;
        if (zoom) {
            target.invokeMethodAsync('Zoom', zoom.x, zoom.y, zoom.factor);
            zoom = null;
        }
        if (move.x || move.y) {
            target.invokeMethodAsync('Pan', move.x, move.y);
            move = { x: 0, y: 0 };
        }
        if (pointer) {
            target.invokeMethodAsync('Point', pointer.x, pointer.y);
            pointer = null;
        }
    };

    const schedule = () => {
        if (!frame) frame = requestAnimationFrame(flush);
    };

    const setSpace = value => {
        space = value;
        element.classList.toggle('can-pan', value);
    };

    const onWheel = e => {
        e.preventDefault();

        // Lines and pages are rare, mice and touchpads report pixels
        const delta = e.deltaMode === 1 ? e.deltaY * 16 : e.deltaMode === 2 ? e.deltaY * 400 : e.deltaY;
        const position = toView(e);
        zoom = { x: position.x, y: position.y, factor: (zoom?.factor ?? 1) * Math.exp(-delta * 0.002) };
        schedule();
    };

    const onPointerDown = e => {
        if ((e.button !== 1) && !((e.button === 0) && space)) return;

        e.preventDefault();
        pan = { id: e.pointerId, x: e.clientX, y: e.clientY, moved: false };
        element.setPointerCapture(e.pointerId);
        element.classList.add('panning');
    };

    const onPointerMove = e => {
        if (pan && (e.pointerId === pan.id)) {
            const x = e.clientX - pan.x;
            const y = e.clientY - pan.y;
            pan.x = e.clientX;
            pan.y = e.clientY;
            if (x || y) {
                pan.moved = true;
                move = { x: move.x + x, y: move.y + y };
            }
        }

        pointer = toView(e);
        schedule();
    };

    const onPointerUp = e => {
        if (!pan || (e.pointerId !== pan.id)) return;

        // The click after panning selects nothing
        suppressClick = pan.moved;
        pan = null;
        element.classList.remove('panning');
        if (element.hasPointerCapture(e.pointerId)) element.releasePointerCapture(e.pointerId);
    };

    const onPointerLeave = () => {
        pointer = null;
        target.invokeMethodAsync('Leave');
    };

    const onClick = e => {
        if (!suppressClick) return;

        suppressClick = false;
        e.stopPropagation();
        e.preventDefault();
    };

    // No scrolling with the middle button
    const onMouseDown = e => {
        if (e.button === 1) e.preventDefault();
    };

    const onKeyDown = e => {
        if ((e.code !== 'Space') || isTyping()) return;

        e.preventDefault();
        if (!space) setSpace(true);
    };

    // A focused button would be clicked otherwise
    const onKeyUp = e => {
        if ((e.code !== 'Space') || !space) return;

        e.preventDefault();
        setSpace(false);
    };

    const onBlur = () => setSpace(false);

    const resize = new ResizeObserver(() => target.invokeMethodAsync('Resize', element.clientWidth, element.clientHeight));

    element.addEventListener('wheel', onWheel, { passive: false });
    element.addEventListener('pointerdown', onPointerDown);
    element.addEventListener('pointermove', onPointerMove);
    element.addEventListener('pointerup', onPointerUp);
    element.addEventListener('pointercancel', onPointerUp);
    element.addEventListener('pointerleave', onPointerLeave);
    element.addEventListener('click', onClick, true);
    element.addEventListener('mousedown', onMouseDown);
    window.addEventListener('keydown', onKeyDown);
    window.addEventListener('keyup', onKeyUp);
    window.addEventListener('blur', onBlur);
    resize.observe(element);

    return {
        dispose: () => {
            if (frame) cancelAnimationFrame(frame);
            resize.disconnect();
            element.removeEventListener('wheel', onWheel);
            element.removeEventListener('pointerdown', onPointerDown);
            element.removeEventListener('pointermove', onPointerMove);
            element.removeEventListener('pointerup', onPointerUp);
            element.removeEventListener('pointercancel', onPointerUp);
            element.removeEventListener('pointerleave', onPointerLeave);
            element.removeEventListener('click', onClick, true);
            element.removeEventListener('mousedown', onMouseDown);
            window.removeEventListener('keydown', onKeyDown);
            window.removeEventListener('keyup', onKeyUp);
            window.removeEventListener('blur', onBlur);
        }
    };
}
