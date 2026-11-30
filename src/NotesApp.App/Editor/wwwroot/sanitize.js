'use strict';
// Белый список разметки. Всё вставленное или загруженное проходит через эту функцию.
window.sanitizeHtml = (() => {
  const IMAGES = 'https://images.notes.example/';
  const ALLOWED = new Set(['P', 'DIV', 'BR', 'H1', 'H2', 'H3', 'B', 'STRONG', 'I', 'EM', 'U', 'S', 'STRIKE',
    'UL', 'OL', 'LI', 'A', 'IMG', 'SPAN', 'FONT', 'BLOCKQUOTE', 'PRE', 'CODE']);
  const DROP = new Set(['SCRIPT', 'STYLE', 'META', 'LINK', 'TITLE', 'HEAD', 'IFRAME', 'FRAME', 'OBJECT',
    'EMBED', 'TEMPLATE', 'SVG', 'MATH', 'NOSCRIPT', 'INPUT', 'BUTTON', 'SELECT', 'TEXTAREA']);
  const BLOCKS = new Set(['TABLE', 'TR', 'SECTION', 'ARTICLE', 'HEADER', 'FOOTER', 'NAV', 'ASIDE', 'FIGURE',
    'FIGCAPTION', 'DL', 'DT', 'DD', 'FORM', 'MAIN']);
  const RENAME = { H4: 'H3', H5: 'H3', H6: 'H3' };
  const STYLES = ['color', 'font-weight', 'font-style', 'text-decoration-line'];

  // Почти чёрный или почти белый текст с чужих страниц не виден в одной из тем.
  function isNeutral(color) {
    const probe = document.createElement('canvas').getContext('2d');
    probe.fillStyle = color;
    const hex = String(probe.fillStyle);
    const channels = hex.startsWith('#')
      ? [1, 3, 5].map(i => parseInt(hex.slice(i, i + 2), 16))
      : (hex.match(/\d+/g) || []).slice(0, 3).map(Number);
    return channels.every(c => c < 70) || channels.every(c => c > 185);
  }

  return function sanitize(html, options = {}) {
    const pasted = options.pasted === true;
    let removedImages = 0;
    const source = new DOMParser().parseFromString(String(html), 'text/html');
    const result = document.createDocumentFragment();

    function copy(node, parent) {
      if (node.nodeType === Node.TEXT_NODE) {
        // Переносы строк между тегами в буфере обмена не должны превращаться в пустые строки.
        if (pasted && !node.textContent.trim() && /[\r\n]/.test(node.textContent)) return;
        parent.appendChild(document.createTextNode(node.textContent));
        return;
      }
      if (node.nodeType !== Node.ELEMENT_NODE) return;

      let tag = node.tagName.toUpperCase();
      if (DROP.has(tag)) return;
      tag = RENAME[tag] || tag;
      if (BLOCKS.has(tag)) tag = 'DIV';
      if (!ALLOWED.has(tag)) {
        node.childNodes.forEach(child => copy(child, parent));
        if (tag === 'TD' || tag === 'TH') parent.appendChild(document.createTextNode(' '));
        return;
      }

      if (tag === 'IMG') {
        const src = node.getAttribute('src') || '';
        if (!src.startsWith(IMAGES) || !/^[A-Za-z0-9]+\.(png|jpg|gif|webp|bmp)$/.test(src.slice(IMAGES.length))) {
          removedImages++;
          return;
        }
        const image = document.createElement('img');
        image.setAttribute('src', src);
        const width = parseInt(node.getAttribute('width'), 10);
        if (width > 0 && width < 10000) image.setAttribute('width', String(width));
        parent.appendChild(image);
        return;
      }

      const element = document.createElement(tag.toLowerCase());
      if (tag === 'UL' && node.classList.contains('checklist')) element.className = 'checklist';
      if (tag === 'LI' && node.hasAttribute('data-checked'))
        element.setAttribute('data-checked', node.getAttribute('data-checked') === 'true' ? 'true' : 'false');
      if (tag === 'A') {
        const href = node.getAttribute('href') || '';
        if (/^(https?:|mailto:)/i.test(href)) element.setAttribute('href', href);
      }
      if (tag === 'FONT') {
        const color = node.getAttribute('color');
        if (color && !(pasted && isNeutral(color))) element.setAttribute('color', color);
      }
      for (const name of STYLES) {
        const value = node.style.getPropertyValue(name);
        if (!value || (pasted && name === 'color' && isNeutral(value))) continue;
        element.style.setProperty(name, value);
      }

      node.childNodes.forEach(child => copy(child, element));
      parent.appendChild(element);
    }

    source.body.childNodes.forEach(node => copy(node, result));
    const holder = document.createElement('div');
    holder.appendChild(result);
    return { html: holder.innerHTML, removedImages };
  };
})();
