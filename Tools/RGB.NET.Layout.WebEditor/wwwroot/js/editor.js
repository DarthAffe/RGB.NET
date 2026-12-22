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

export function confirmMessage(message) {
    return window.confirm(message);
}

// The browser asks with a text of its own
const onBeforeUnload = e => e.preventDefault();

export function warnOnLeave(isEnabled) {
    if (isEnabled)
        window.addEventListener('beforeunload', onBeforeUnload);
    else
        window.removeEventListener('beforeunload', onBeforeUnload);
}

// Inputs and the source editor keep their keys, Monaco does not always focus an input
function isTyping() {
    const element = document.activeElement;
    return !!element && (element.isContentEditable || ['INPUT', 'TEXTAREA', 'SELECT'].includes(element.tagName) || !!element.closest('.monaco-editor'));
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

// The keys that edit the layout, with ctrl or cmd and without, and the ones that choose a tool or turn the grid off and on
const CONTROL_KEYS = ['a', 'y', 'z'];
const KEYS = ['ArrowLeft', 'ArrowRight', 'ArrowUp', 'ArrowDown', 'Delete', 'Backspace', 'Escape'];
const TOOL_KEYS = ['v', 'h', 'm', 'p', 'g'];

// Keys of an edited shape or outline (the classes tool-editshape and tool-editoutline): corner or smooth and done,
// Enter closes a shape drawn with the pen (tool-pen) and slices (tool-slice)
const SHAPE_KEYS = ['c', 'Enter'];

// A press that moves less than this in px is a click
const DRAG_DISTANCE = 4;

// The wheel zooms, dragging with the middle button, with space held or with the pan tool (the class tool-pan) pans.
// Dragging with the left button selects, moves, resizes or measures, .NET decides what by the tool and the LED (data-id) or handle (data-handle) it starts on.
// A double-click edits the shape of a LED or adds a point to it.
// Positions are in px of the view, changes are sent once per frame, so .NET draws no more often than the screen.
export function attachView(element, target) {
    let space = false;
    let pan = null;
    let press = null;
    let suppressClick = false;
    let frame = 0;
    let zoom = null;
    let move = { x: 0, y: 0 };
    let drag = null;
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
        if (drag) {
            target.invokeMethodAsync('DragMove', drag.x, drag.y, drag.free);
            drag = null;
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
        // The buttons on the view are clicked with every tool
        if (e.target.closest('.view-tools, .view-notice-close')) return;

        if ((e.button === 1) || ((e.button === 0) && (space || element.classList.contains('tool-pan')))) {
            e.preventDefault();
            pan = { id: e.pointerId, x: e.clientX, y: e.clientY, moved: false };
            element.setPointerCapture(e.pointerId);
            element.classList.add('panning');
            return;
        }

        if ((e.button !== 0) || press || !e.target.closest('svg.layout')) return;

        // A field that is typed into keeps its value
        if (isTyping()) document.activeElement.blur();

        const position = toView(e);
        press = {
            id: e.pointerId,
            x: position.x,
            y: position.y,
            clientX: e.clientX,
            clientY: e.clientY,
            led: e.target.closest('[data-id]')?.getAttribute('data-id') ?? null,
            handle: e.target.closest('[data-handle]')?.getAttribute('data-handle') ?? null,
            adding: e.shiftKey || e.ctrlKey || e.metaKey,
            free: e.altKey,
            dragging: false,
            cancelled: false
        };
        element.setPointerCapture(e.pointerId);
    };

    const onPointerMove = e => {
        if (press && (e.pointerId === press.id) && !press.cancelled) {
            if (!press.dragging && (Math.hypot(e.clientX - press.clientX, e.clientY - press.clientY) >= DRAG_DISTANCE)) {
                press.dragging = true;
                target.invokeMethodAsync('DragStart', press.x, press.y, press.led, press.handle, press.adding, press.free);
            }

            if (press.dragging) {
                const position = toView(e);
                drag = { x: position.x, y: position.y, free: e.altKey };
            }
        }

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

    const release = e => {
        if (element.hasPointerCapture(e.pointerId)) element.releasePointerCapture(e.pointerId);
    };

    const onPointerUp = e => {
        if (press && (e.pointerId === press.id)) {
            if (!press.dragging)
                target.invokeMethodAsync('Click', press.x, press.y, press.led, press.handle, press.adding, e.altKey);
            else if (!press.cancelled) {
                // The last position is sent with the end
                const position = toView(e);
                drag = null;
                target.invokeMethodAsync('DragEnd', position.x, position.y, e.altKey);
            }

            press = null;
            release(e);
            return;
        }

        if (!pan || (e.pointerId !== pan.id)) return;

        // The click after panning selects nothing
        suppressClick = pan.moved;
        pan = null;
        element.classList.remove('panning');
        release(e);
    };

    const onPointerCancel = e => {
        if (press && (e.pointerId === press.id)) {
            if (press.dragging && !press.cancelled) {
                drag = null;
                target.invokeMethodAsync('DragCancel');
            }

            press = null;
            release(e);
            return;
        }

        onPointerUp(e);
    };

    const onPointerLeave = () => {
        pointer = null;
        target.invokeMethodAsync('Leave');
    };

    // The pointer is captured by the view while pressed, so the target is the view and not what is under the pointer
    const onDoubleClick = e => {
        const hit = document.elementFromPoint(e.clientX, e.clientY);
        if ((e.button !== 0) || !hit?.closest('svg.layout') || space || element.classList.contains('tool-pan')) return;

        const position = toView(e);
        target.invokeMethodAsync('DoubleClick', position.x, position.y,
            hit.closest('[data-id]')?.getAttribute('data-id') ?? null,
            hit.closest('[data-handle]')?.getAttribute('data-handle') ?? null);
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
        // Keys go to inputs and dialogs
        if (isTyping() || document.querySelector('.dialog-backdrop')) return;

        if (e.code === 'Space') {
            e.preventDefault();
            if (!space) setSpace(true);
            return;
        }

        if ((e.key === 'Escape') && press?.dragging && !press.cancelled) {
            e.preventDefault();
            press.cancelled = true;
            drag = null;
            target.invokeMethodAsync('DragCancel');
            return;
        }

        const control = e.ctrlKey || e.metaKey;
        const shapeKeys = element.classList.contains('tool-editshape') || element.classList.contains('tool-editoutline') ? SHAPE_KEYS
            : element.classList.contains('tool-pen') || element.classList.contains('tool-slice') ? ['Enter'] : [];
        if (!e.altKey && !control && !e.shiftKey && shapeKeys.includes(e.key)) {
            e.preventDefault();
            target.invokeMethodAsync('Key', e.key, false, false);
            return;
        }

        if (!e.altKey && !control && !e.shiftKey && TOOL_KEYS.includes(e.key.toLowerCase())) {
            e.preventDefault();
            target.invokeMethodAsync('Key', e.key.toLowerCase(), false, false);
            return;
        }

        if (e.altKey || !(control ? CONTROL_KEYS.includes(e.key.toLowerCase()) : KEYS.includes(e.key))) return;

        e.preventDefault();
        target.invokeMethodAsync('Key', e.key, e.shiftKey, control);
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
    element.addEventListener('pointercancel', onPointerCancel);
    element.addEventListener('pointerleave', onPointerLeave);
    element.addEventListener('click', onClick, true);
    element.addEventListener('dblclick', onDoubleClick);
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
            element.removeEventListener('pointercancel', onPointerCancel);
            element.removeEventListener('pointerleave', onPointerLeave);
            element.removeEventListener('click', onClick, true);
            element.removeEventListener('dblclick', onDoubleClick);
            element.removeEventListener('mousedown', onMouseDown);
            window.removeEventListener('keydown', onKeyDown);
            window.removeEventListener('keyup', onKeyUp);
            window.removeEventListener('blur', onBlur);
        }
    };
}

// Dragging the handle changes the height of the panel below it, the view above keeps the rest
export function attachSplitter(handle, panel) {
    let drag = null;

    const onPointerDown = e => {
        if (e.button !== 0) return;

        e.preventDefault();
        drag = { id: e.pointerId, y: e.clientY, height: panel.getBoundingClientRect().height };
        handle.setPointerCapture(e.pointerId);
        handle.classList.add('dragging');
    };

    const onPointerMove = e => {
        if (!drag || (e.pointerId !== drag.id)) return;

        const maximum = Math.max((panel.parentElement?.getBoundingClientRect().height ?? 600) - 160, 120);
        const height = Math.min(Math.max(drag.height + (drag.y - e.clientY), 120), maximum);
        panel.style.height = `${Math.round(height)}px`;
    };

    const onPointerUp = e => {
        if (!drag || (e.pointerId !== drag.id)) return;

        drag = null;
        if (handle.hasPointerCapture(e.pointerId)) handle.releasePointerCapture(e.pointerId);
        handle.classList.remove('dragging');
    };

    handle.addEventListener('pointerdown', onPointerDown);
    handle.addEventListener('pointermove', onPointerMove);
    handle.addEventListener('pointerup', onPointerUp);
    handle.addEventListener('pointercancel', onPointerUp);

    return {
        dispose: () => {
            handle.removeEventListener('pointerdown', onPointerDown);
            handle.removeEventListener('pointermove', onPointerMove);
            handle.removeEventListener('pointerup', onPointerUp);
            handle.removeEventListener('pointercancel', onPointerUp);
        }
    };
}

// Copied with a click, false if the browser does not allow it
export async function copyText(text) {
    try {
        await navigator.clipboard.writeText(text);
        return true;
    } catch {
        return false;
    }
}

// Monaco comes with BlazorMonaco, it is only loaded when the source is shown the first time
const MONACO = '_content/BlazorMonaco/lib/monaco-editor/min/vs';

// Text changes are sent once typing pauses this long in ms
const TYPING_PAUSE = 400;

let monacoLoading = null;

function loadScript(source) {
    return new Promise((resolve, reject) => {
        const script = document.createElement('script');
        script.src = source;
        script.onload = resolve;
        script.onerror = () => reject(new Error(`${source} could not be loaded.`));
        document.head.appendChild(script);
    });
}

function loadMonaco(schema, schemaUri) {
    monacoLoading ??= (async () => {
        const base = new URL(MONACO, document.baseURI).href;

        // The loader takes its configuration from a global require
        window.require = { paths: { vs: base } };
        await loadScript(`${base}/loader.js`);
        await new Promise((resolve, reject) => window.require(['vs/editor/editor.main'], resolve, reject));

        // The colors of the editor
        monaco.editor.defineTheme('rgbnet', {
            base: 'vs-dark',
            inherit: true,
            rules: [],
            colors: {
                'editor.background': '#12151A',
                'editor.lineHighlightBackground': '#16263A80',
                'editorLineNumber.foreground': '#6B7382',
                'editorLineNumber.activeForeground': '#C9CED8',
                'editor.selectionBackground': '#264F78',
                'editorWidget.background': '#15181E',
                'editorWidget.border': '#272C36',
                'editorGutter.background': '#12151A'
            }
        });

        // The schema completes and describes, the problems come from the checks like in the view
        monaco.languages.json.jsonDefaults.setDiagnosticsOptions({
            validate: false,
            allowComments: true,
            enableSchemaRequest: false,
            schemas: [{ uri: schemaUri, fileMatch: ['*'], schema: JSON.parse(schema) }]
        });
    })();

    // A failed load can be tried again
    monacoLoading.catch(() => monacoLoading = null);
    return monacoLoading;
}

// The text of the shown layout. Typing is reported to SourceChanged of the target once it pauses, or when the editor loses the focus.
export async function attachSource(element, target, text, schema, schemaUri) {
    await loadMonaco(schema, schemaUri);

    const model = monaco.editor.createModel(text, 'json');
    const editor = monaco.editor.create(element, {
        model,
        automaticLayout: true,
        minimap: { enabled: false },
        scrollBeyondLastLine: false,
        fixedOverflowWidgets: true,
        tabSize: 2,
        fontSize: 13,
        fontFamily: "'JetBrains Mono', 'Cascadia Mono', Consolas, ui-monospace, monospace",
        theme: 'rgbnet'
    });

    let timer = 0;
    let applying = false;

    const send = () => {
        timer = 0;
        target.invokeMethodAsync('SourceChanged', model.getValue());
    };

    const cancel = () => {
        if (timer) clearTimeout(timer);
        timer = 0;
    };

    model.onDidChangeContent(() => {
        if (applying) return;

        cancel();
        timer = setTimeout(send, TYPING_PAUSE);
    });

    editor.onDidBlurEditorText(() => {
        if (!timer) return;

        cancel();
        send();
    });

    return {
        // A new layout starts its own history, a change of the shown one can be undone in the editor
        setText: (value, isNewLayout) => {
            cancel();
            if (model.getValue() === value) return;

            applying = true;
            try {
                if (isNewLayout) {
                    model.setValue(value);
                } else {
                    editor.pushUndoStop();
                    editor.executeEdits('rgbnet', [{ range: model.getFullModelRange(), text: value }]);
                    editor.pushUndoStop();
                }
            } finally {
                applying = false;
            }
        },

        setProblems: (lines, positions, messages, errors) => {
            const count = model.getLineCount();
            monaco.editor.setModelMarkers(model, 'rgbnet', messages.map((message, i) => {
                const line = Math.min(Math.max(lines[i], 1), count);
                return {
                    severity: errors[i] ? monaco.MarkerSeverity.Error : monaco.MarkerSeverity.Warning,
                    message,
                    startLineNumber: line,
                    startColumn: Math.max(positions[i], 1),
                    endLineNumber: line,
                    endColumn: model.getLineMaxColumn(line)
                };
            }));
        },

        reveal: (line, position) => {
            editor.revealLineInCenterIfOutsideViewport(line);
            editor.setPosition({ lineNumber: line, column: Math.max(position, 1) });
            editor.focus();
        },

        dispose: () => {
            cancel();
            editor.dispose();
            model.dispose();
        }
    };
}
