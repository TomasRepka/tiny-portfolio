(() => {
    const token = document.querySelector('#antiforgery-form input[name="__RequestVerificationToken"]').value;
    const input = document.querySelector('#uploads');
    const dropZone = document.querySelector('#drop-zone');
    const list = document.querySelector('#documents');
    const empty = document.querySelector('#empty');
    const totals = document.querySelector('#totals');
    const notice = document.querySelector('#notice');
    const progress = document.querySelector('#progress');
    const merge = document.querySelector('#merge');
    const clear = document.querySelector('#clear');
    let documents = JSON.parse(document.querySelector('#initial-documents').textContent);
    let busy = false;

    function message(text, isError = false) {
        notice.textContent = text;
        notice.className = text ? `alert ${isError ? 'alert-danger' : 'alert-success'}` : 'alert d-none';
    }
    function setProgress(text) {
        progress.textContent = text;
        progress.classList.toggle('d-none', !text);
    }
    function size(bytes) {
        return bytes < 1024 * 1024 ? `${(bytes / 1024).toFixed(1)} KB` : `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
    }
    function render() {
        list.replaceChildren();
        empty.hidden = documents.length > 0;
        for (const [index, doc] of documents.entries()) {
            const row = document.createElement('li');
            row.className = 'list-group-item px-0 d-flex justify-content-between align-items-center gap-3';
            const details = document.createElement('div');
            const name = document.createElement('div');
            name.className = 'fw-semibold document-name';
            name.textContent = doc.originalFileName;
            const meta = document.createElement('div');
            meta.className = 'small text-secondary';
            meta.textContent = `${doc.pageCount} ${doc.pageCount === 1 ? 'page' : 'pages'} · ${size(doc.fileSizeBytes)}`;
            details.append(name, meta);
            const actions = document.createElement('div');
            actions.className = 'd-flex flex-wrap justify-content-end gap-1';
            for (const [label, offset] of [['Move Up', -1], ['Move Down', 1]]) {
                const button = document.createElement('button');
                button.type = 'button';
                button.className = 'btn btn-sm btn-outline-secondary';
                button.textContent = label;
                button.setAttribute('aria-label', `${label} ${doc.originalFileName}`);
                button.disabled = busy || index + offset < 0 || index + offset >= documents.length;
                button.addEventListener('click', () => {
                    const target = index + offset;
                    [documents[index], documents[target]] = [documents[target], documents[index]];
                    render();
                    const movedRow = list.children[target];
                    const nextButton = movedRow.querySelectorAll('button')[offset < 0 ? 0 : 1];
                    if (!nextButton.disabled) nextButton.focus();
                    else movedRow.querySelector('button:not(:disabled)')?.focus();
                });
                actions.append(button);
            }
            const remove = document.createElement('button');
            remove.type = 'button';
            remove.className = 'btn btn-sm btn-outline-danger';
            remove.textContent = 'Remove';
            remove.setAttribute('aria-label', `Remove ${doc.originalFileName}`);
            remove.disabled = busy;
            remove.addEventListener('click', () => removeDocument(doc.id));
            actions.append(remove);
            row.append(details, actions);
            list.append(row);
        }
        const pages = documents.reduce((sum, doc) => sum + doc.pageCount, 0);
        totals.textContent = `${documents.length} ${documents.length === 1 ? 'document' : 'documents'} · ${pages} ${pages === 1 ? 'page' : 'pages'}`;
        merge.disabled = busy || documents.length < 2;
        clear.disabled = busy || documents.length === 0;
        input.disabled = busy;
    }
    async function post(handler, data) {
        data.append('__RequestVerificationToken', token);
        const response = await fetch(`?handler=${handler}`, { method: 'POST', body: data });
        if (!response.ok) {
            let error = response.status === 413 ? 'The upload is too large.' : 'The request could not be completed.';
            try { error = (await response.json()).error || error; } catch { }
            throw new Error(error);
        }
        return response;
    }
    async function run(action, status = 'Processing…') {
        if (busy) return;
        busy = true; render(); message(''); setProgress(status);
        try { await action(); } catch (error) { message(error.message || 'The request could not be completed.', true); }
        finally { busy = false; setProgress(''); render(); }
    }
    function uploadFiles(files) {
        if (busy || !files.length) return;
        const data = new FormData();
        for (const file of files) data.append('uploads', file);
        run(async () => {
            const result = await (await post('Upload', data)).json();
            setProgress('Processing upload results…');
            documents.push(...result.accepted);
            const added = `${result.accepted.length} ${result.accepted.length === 1 ? 'file' : 'files'} added.`;
            const errors = result.errors.map(e => `${e.fileName || 'File'}: ${e.error}`);
            message([added, ...errors].join('\n'), errors.length > 0);
        }, 'Uploading and validating files…');
    }
    input.addEventListener('change', () => {
        uploadFiles(input.files);
        input.value = '';
    });
    const hasFiles = event => Array.from(event.dataTransfer?.types || []).includes('Files');
    for (const type of ['dragover', 'drop']) {
        window.addEventListener(type, event => {
            if (hasFiles(event)) event.preventDefault();
        });
    }
    dropZone.addEventListener('dragover', event => {
        if (!hasFiles(event)) return;
        event.preventDefault();
        event.dataTransfer.dropEffect = busy ? 'none' : 'copy';
        dropZone.classList.toggle('dragging', !busy);
    });
    dropZone.addEventListener('dragleave', event => {
        if (!dropZone.contains(event.relatedTarget)) dropZone.classList.remove('dragging');
    });
    dropZone.addEventListener('drop', event => {
        if (!hasFiles(event)) return;
        event.preventDefault();
        dropZone.classList.remove('dragging');
        uploadFiles(event.dataTransfer.files);
    });
    function removeDocument(id) {
        run(async () => {
            const data = new FormData(); data.append('documentId', id);
            const remaining = (await (await post('Remove', data)).json()).documents;
            const byId = new Map(remaining.map(doc => [doc.id, doc]));
            documents = documents.filter(doc => byId.has(doc.id)).map(doc => byId.get(doc.id));
            const known = new Set(documents.map(doc => doc.id));
            documents.push(...remaining.filter(doc => !known.has(doc.id)));
        });
    }
    clear.addEventListener('click', () => run(async () => {
        documents = (await (await post('Clear', new FormData())).json()).documents;
    }));
    merge.addEventListener('click', () => run(async () => {
        if (documents.length < 2) throw new Error('Select at least two valid documents.');
        const data = new FormData();
        for (const doc of documents) data.append('documentIds', doc.id);
        const filename = document.querySelector('#outputFilename').value;
        data.append('outputFilename', filename);
        const response = await post('Merge', data);
        if (!(response.headers.get('content-type') || '').toLowerCase().startsWith('application/pdf'))
            throw new Error('The server did not return a PDF download.');
        setProgress('Preparing download…');
        const blob = await response.blob();
        const url = URL.createObjectURL(blob);
        const link = document.createElement('a');
        link.href = url;
        link.download = filename.trim() || document.querySelector('#outputFilename').defaultValue;
        document.body.append(link); link.click(); link.remove();
        setTimeout(() => URL.revokeObjectURL(url), 60000);
        message('Your merged PDF is ready.');
    }, 'Merging documents…'));
    render();
})();
