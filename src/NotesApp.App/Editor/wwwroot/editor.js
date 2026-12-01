'use strict';
(() => {
  const SEND_DELAY = 250;
  const MAX_IMAGE = 50 * 1024 * 1024;
  const IMAGE_TYPES = /^image\/(png|jpeg|gif|webp|bmp)$/;
  const SENTINEL = '#010203'; // временный цвет, которым помечается "вернуть обычный цвет"

  const host = window.chrome && window.chrome.webview;
  const post = message => host && host.postMessage(message);

  const toolbar = document.getElementById('toolbar');
  const scroll = document.getElementById('scroll');
  const sheet = document.getElementById('sheet');
  const resizer = document.getElementById('resizer');
  const handle = document.getElementById('handle');
  let editor = document.getElementById('editor');

  let noteId = null;
  let timer = 0;
  let dirty = false;
  let savedRange = null;
  let selectedImage = null;
  let internalDrag = false;

  // ---------- сохранение ----------

  function snapshot() {
    const empty = isEmpty();
    return { noteId, html: empty ? '' : editor.innerHTML, text: empty ? '' : editor.innerText.trim() };
  }

  function isEmpty() {
    return !editor.textContent && !editor.querySelector('img, li, h1, h2, h3');
  }

  function changed() {
    if (noteId === null) return;
    editor.classList.toggle('empty', isEmpty());
    dirty = true;
    clearTimeout(timer);
    timer = setTimeout(send, SEND_DELAY);
  }

  function send() {
    clearTimeout(timer);
    if (!dirty || noteId === null) return;
    dirty = false;
    post({ type: 'change', ...snapshot() });
  }

  // ---------- выделение ----------

  function rememberSelection() {
    const selection = getSelection();
    if (selection.rangeCount && editor.contains(selection.getRangeAt(0).commonAncestorContainer))
      savedRange = selection.getRangeAt(0).cloneRange();
  }

  function restoreSelection() {
    if (noteId === null) return false;
    editor.focus({ preventScroll: true });
    const range = document.createRange();
    if (savedRange && editor.contains(savedRange.commonAncestorContainer)) {
      range.setStart(savedRange.startContainer, savedRange.startOffset);
      range.setEnd(savedRange.endContainer, savedRange.endOffset);
    } else {
      range.selectNodeContents(editor);
      range.collapse(false);
    }
    const selection = getSelection();
    selection.removeAllRanges();
    selection.addRange(range);
    return true;
  }

  function closest(selector) {
    const selection = getSelection();
    if (!selection.rangeCount) return null;
    let node = selection.getRangeAt(0).startContainer;
    if (node.nodeType !== Node.ELEMENT_NODE) node = node.parentElement;
    const found = node && node.closest(selector);
    return found && found !== editor && editor.contains(found) ? found : null;
  }

  // ---------- форматирование ----------

  function exec(command, value) {
    document.execCommand(command, false, value);
  }

  function setColor(color) {
    exec('styleWithCSS', true);
    exec('foreColor', color === 'default' ? SENTINEL : color);
    exec('styleWithCSS', false);
    stripSentinel();
  }

  function stripSentinel() {
    editor.querySelectorAll('[style*="rgb(1, 2, 3)"]').forEach(e => e.style.removeProperty('color'));
    editor.querySelectorAll('font[color="' + SENTINEL + '"]').forEach(e => e.removeAttribute('color'));
  }

  function selectedItems() {
    const selection = getSelection();
    if (!selection.rangeCount) return [];
    const range = selection.getRangeAt(0);
    const current = closest('li');
    if (range.collapsed) return current ? [current] : [];
    const items = [...editor.querySelectorAll('li')].filter(li => range.intersectsNode(li));
    return items.length ? items : current ? [current] : [];
  }

  // Переносит выбранные пункты в список нужного вида, не затрагивая соседние пункты.
  function retype(items, checklist) {
    const selection = getSelection();
    const range = selection.rangeCount ? selection.getRangeAt(0) : null;
    const saved = range && [range.startContainer, range.startOffset, range.endContainer, range.endOffset];
    const lists = new Set(items.map(li => li.parentElement));

    for (const list of lists) {
      const all = [...list.children];
      const picked = all.filter(li => items.includes(li));
      if (!picked.length) continue;
      const first = all.indexOf(picked[0]);
      const last = all.indexOf(picked[picked.length - 1]);

      const target = document.createElement('ul');
      if (checklist) target.className = 'checklist';
      const tail = list.cloneNode(false);
      all.slice(last + 1).forEach(li => tail.appendChild(li));
      all.slice(first, last + 1).forEach(li => {
        if (checklist) li.setAttribute('data-checked', li.getAttribute('data-checked') || 'false');
        else li.removeAttribute('data-checked');
        target.appendChild(li);
      });
      list.after(target);
      if (tail.children.length) target.after(tail);
      if (!list.children.length) list.remove();
    }

    if (saved) {
      try {
        const restored = document.createRange();
        restored.setStart(saved[0], saved[1]);
        restored.setEnd(saved[2], saved[3]);
        selection.removeAllRanges();
        selection.addRange(restored);
      } catch { /* узел выделения исчез при перестройке: оставляем как есть */ }
    }
  }

  function toggleList(kind) {
    const wantCheck = kind === 'check';
    const list = closest('ul, ol');
    if (list && list.tagName === 'UL') {
      if (list.classList.contains('checklist') === wantCheck) exec('insertUnorderedList'); // выйти из списка
      else retype(selectedItems(), wantCheck);
    } else {
      exec('insertUnorderedList');
      enterList();
      retype(selectedItems(), wantCheck);
    }
  }

  // В пустой заметке браузер оставляет курсор перед новым списком, а не внутри него.
  function enterList() {
    const selection = getSelection();
    if (!selection.rangeCount || closest('li')) return;
    const range = selection.getRangeAt(0);
    const next = range.startContainer.childNodes[range.startOffset];
    if (!(next instanceof Element)) return;
    const item = next.matches('li') ? next : next.querySelector('li');
    if (item) selection.collapse(item, 0);
  }

  function toggleItem(item) {
    item.setAttribute('data-checked', item.getAttribute('data-checked') === 'true' ? 'false' : 'true');
    changed();
  }

  function updateToolbar() {
    if (noteId === null) return;
    for (const button of toolbar.querySelectorAll('[data-cmd]')) {
      const command = button.dataset.cmd;
      if (['bold', 'italic', 'underline', 'strikeThrough', 'insertOrderedList'].includes(command))
        button.classList.toggle('active', document.queryCommandState(command));
    }
    const list = closest('ul');
    const check = !!list && list.classList.contains('checklist');
    toolbar.querySelector('[data-list="check"]').classList.toggle('active', check);
    toolbar.querySelector('[data-list="bullet"]').classList.toggle('active', !!list && !check);
    for (const button of toolbar.querySelectorAll('[data-block]'))
      button.classList.toggle('active', button.dataset.block !== 'div' && !!closest(button.dataset.block));
  }

  // Кнопки не должны забирать фокус и сбрасывать выделение.
  toolbar.addEventListener('mousedown', e => { if (e.target.closest('button')) e.preventDefault(); });

  toolbar.addEventListener('click', e => {
    const button = e.target.closest('button');
    if (!button || noteId === null) return;
    const { cmd, block, list, color, app } = button.dataset;
    restoreSelection();
    if (app) {
      send();
      post({ type: 'command', name: app });
      return;
    }
    hideResizer();
    if (cmd) exec(cmd);
    if (block) exec('formatBlock', block !== 'div' && closest(block) ? 'div' : block);
    if (list) toggleList(list);
    if (color) setColor(color);
    changed();
    updateToolbar();
  });

  document.getElementById('customColor').addEventListener('input', e => {
    if (!restoreSelection()) return;
    setColor(e.target.value);
    changed();
  });

  // ---------- картинки ----------

  function showResizer(image) {
    selectedImage = image;
    const base = sheet.getBoundingClientRect();
    const box = image.getBoundingClientRect();
    Object.assign(resizer.style, {
      left: (box.left - base.left) + 'px', top: (box.top - base.top) + 'px',
      width: box.width + 'px', height: box.height + 'px'
    });
    resizer.hidden = false;
  }

  function hideResizer() {
    selectedImage = null;
    resizer.hidden = true;
  }

  handle.addEventListener('pointerdown', e => {
    if (!selectedImage) return;
    e.preventDefault();
    const image = selectedImage;
    const startX = e.clientX;
    const startWidth = image.getBoundingClientRect().width;
    const maxWidth = editor.clientWidth - 36;
    handle.setPointerCapture(e.pointerId);

    const move = m => {
      const width = Math.round(Math.min(maxWidth, Math.max(40, startWidth + m.clientX - startX)));
      image.setAttribute('width', String(width));
      showResizer(image);
    };
    const stop = () => {
      handle.removeEventListener('pointermove', move);
      handle.removeEventListener('pointerup', stop);
      handle.removeEventListener('pointercancel', stop);
      changed();
    };
    handle.addEventListener('pointermove', move);
    handle.addEventListener('pointerup', stop);
    handle.addEventListener('pointercancel', stop);
  });

  new ResizeObserver(() => { if (selectedImage) showResizer(selectedImage); }).observe(sheet);

  function sendImage(file, id) {
    if (file.size > MAX_IMAGE) {
      post({ type: 'warning', message: 'Картинка больше 50 МБ. Прикрепите её как файл.' });
      return;
    }
    const reader = new FileReader();
    reader.onload = () => post({ type: 'image', noteId: id, data: String(reader.result).split(',')[1] || '' });
    reader.onerror = () => post({ type: 'warning', message: 'Не удалось прочитать картинку.' });
    reader.readAsDataURL(file);
  }

  // Приложение получает настоящие пути файлов и само решает: вставить картинку или прикрепить.
  function sendFiles(files) {
    if (!files.length) return;
    if (host && host.postMessageWithAdditionalObjects)
      host.postMessageWithAdditionalObjects({ type: 'files', noteId }, files);
    else
      post({ type: 'warning', message: 'Обновите Microsoft Edge WebView2 Runtime или используйте кнопку «Файл».' });
  }

  function insertSanitized(html) {
    const clean = window.sanitizeHtml(html, { pasted: true });
    if (clean.html) exec('insertHTML', clean.html);
    if (clean.removedImages)
      post({ type: 'warning', message: 'Картинки по ссылкам не вставлены. Скопируйте нужную картинку отдельно.' });
  }

  // ---------- события редактора (висят на постоянном контейнере) ----------

  sheet.addEventListener('paste', e => {
    e.preventDefault();
    if (noteId === null || !e.clipboardData) return;
    const files = [...e.clipboardData.files];
    const html = e.clipboardData.getData('text/html');
    const text = e.clipboardData.getData('text/plain');

    if (files.length && !text) {
      sendFiles(files.filter(f => !IMAGE_TYPES.test(f.type)));
      files.filter(f => IMAGE_TYPES.test(f.type)).forEach(f => sendImage(f, noteId));
    } else if (html) insertSanitized(html);
    else if (text) exec('insertText', text);
  });

  sheet.addEventListener('dragstart', () => { internalDrag = true; });
  document.addEventListener('dragend', () => { internalDrag = false; });

  document.addEventListener('dragover', e => {
    if (internalDrag && e.target !== document && editor.contains(e.target)) return;
    e.preventDefault();
    if (e.dataTransfer) e.dataTransfer.dropEffect = noteId === null ? 'none' : 'copy';
  });

  document.addEventListener('drop', e => {
    const inside = editor.contains(e.target);
    if (internalDrag && inside) {
      // Перемещение внутри заметки выполняет сам браузер.
      internalDrag = false;
      hideResizer();
      return;
    }
    e.preventDefault();
    internalDrag = false;
    if (noteId === null || !e.dataTransfer) return;

    const point = inside && document.caretRangeFromPoint(e.clientX, e.clientY);
    if (point) savedRange = point;
    restoreSelection();

    const files = [...e.dataTransfer.files];
    if (files.length) sendFiles(files);
    else {
      const html = e.dataTransfer.getData('text/html');
      const text = e.dataTransfer.getData('text/plain');
      if (html) insertSanitized(html);
      else if (text) exec('insertText', text);
    }
  });

  sheet.addEventListener('input', e => {
    hideResizer();
    if (e.inputType === 'insertParagraph') {
      const item = closest('ul.checklist > li');
      if (item) {
        // Новый пункт не должен наследовать галочку. Enter в начале строки создаёт пустой пункт выше.
        const previous = item.previousElementSibling;
        const insertedAbove = previous && !previous.textContent && !previous.querySelector('img') &&
          (item.textContent || item.querySelector('img'));
        (insertedAbove ? previous : item).setAttribute('data-checked', 'false');
      }
    }
    stripSentinel();
    changed();
  });

  sheet.addEventListener('mousedown', e => {
    if (e.button !== 0 || !(e.target instanceof Element)) return;
    const item = e.target.closest('ul.checklist > li');
    if (!item || !editor.contains(item)) return;
    const box = item.getBoundingClientRect();
    if (e.clientX - box.left < 26 && e.clientY - box.top < 28) {
      e.preventDefault();
      toggleItem(item);
    }
  });

  sheet.addEventListener('click', e => {
    if (e.target === handle) return;
    if (e.target.tagName === 'IMG' && editor.contains(e.target)) {
      const range = document.createRange();
      range.selectNode(e.target);
      getSelection().removeAllRanges();
      getSelection().addRange(range);
      showResizer(e.target);
      return;
    }
    hideResizer();
    const link = e.target.closest && e.target.closest('a[href]');
    if (link) {
      e.preventDefault();
      if (e.ctrlKey) post({ type: 'link', url: link.href });
    }
  });

  sheet.addEventListener('dblclick', e => {
    if (e.target.tagName !== 'IMG') return;
    e.target.removeAttribute('width');
    showResizer(e.target);
    changed();
  });

  sheet.addEventListener('keydown', e => {
    if (e.key === 'Enter' && e.ctrlKey) {
      const item = closest('ul.checklist > li');
      if (item) { e.preventDefault(); toggleItem(item); }
    } else if (e.key === 'Tab' && closest('li')) {
      e.preventDefault();
      const wasCheck = !!closest('ul.checklist');
      exec(e.shiftKey ? 'outdent' : 'indent');
      // Вложенный пункт чек-листа должен остаться пунктом чек-листа.
      const item = wasCheck && closest('li');
      if (item && item.parentElement.tagName === 'UL') {
        item.parentElement.classList.add('checklist');
        if (!item.hasAttribute('data-checked')) item.setAttribute('data-checked', 'false');
      }
      changed();
    }
  });

  document.addEventListener('selectionchange', () => { rememberSelection(); updateToolbar(); });

  // ---------- интерфейс для приложения ----------

  // Новый элемент для каждой заметки: история отмены не переходит из одной заметки в другую.
  function mount(html, editable) {
    clearTimeout(timer);
    dirty = false;
    savedRange = null;
    hideResizer();
    const next = document.createElement('div');
    next.id = 'editor';
    next.spellcheck = true;
    next.contentEditable = editable ? 'true' : 'false';
    next.setAttribute('role', 'textbox');
    next.setAttribute('aria-multiline', 'true');
    next.setAttribute('aria-label', 'Текст заметки');
    next.innerHTML = window.sanitizeHtml(html).html;
    editor.replaceWith(next);
    editor = next;
    editor.classList.toggle('empty', editable && isEmpty());
    toolbar.querySelectorAll('button, input').forEach(b => { b.disabled = !editable; });
    scroll.scrollTop = 0;
  }

  window.editorApi = {
    load(id, html) {
      send(); // набранное в прежней заметке не должно потеряться
      noteId = id;
      mount(html, true);
      exec('defaultParagraphSeparator', 'div');
      exec('styleWithCSS', false);
    },
    unload() {
      send();
      noteId = null;
      mount('', false);
    },
    takePending() {
      if (!dirty || noteId === null) return null;
      clearTimeout(timer);
      dirty = false;
      return snapshot();
    },
    insertImage(id, url) {
      if (id !== noteId || !restoreSelection()) return;
      getSelection().collapseToEnd();
      const image = document.createElement('img');
      image.setAttribute('src', url);
      exec('insertHTML', image.outerHTML);
      rememberSelection();
      changed();
    },
    setTheme(dark) {
      document.body.classList.toggle('dark', dark);
    },
    preparePrint(title, files) {
      hideResizer();
      document.getElementById('printTitle').textContent = title;
      const box = document.getElementById('printFiles');
      box.replaceChildren();
      if (!files.length) return;
      const heading = document.createElement('h3');
      heading.textContent = 'Вложения';
      const list = document.createElement('ul');
      for (const line of files) {
        const item = document.createElement('li');
        item.textContent = line;
        list.appendChild(item);
      }
      box.append(heading, list);
    },
    finishPrint() {
      document.getElementById('printTitle').textContent = '';
      document.getElementById('printFiles').replaceChildren();
    },
    getText() {
      // Копия нужна, чтобы дописать отметки чек-листа, не меняя саму заметку.
      const copy = editor.cloneNode(true);
      copy.querySelectorAll('ul.checklist > li').forEach(li =>
        li.prepend(li.getAttribute('data-checked') === 'true' ? '[x] ' : '[ ] '));
      sheet.appendChild(copy);
      const text = copy.innerText;
      copy.remove();
      return text;
    },
    focus() {
      if (restoreSelection()) rememberSelection();
    }
  };

  mount('', false);
  post({ type: 'ready' });
})();
