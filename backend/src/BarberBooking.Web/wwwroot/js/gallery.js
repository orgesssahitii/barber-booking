// Lightbox for the gallery grid (Views/Shared/_GalleryGrid.cshtml). Without this script every photo is a plain
// link to the large file. With it: a native modal <dialog> (focus stays inside, Escape closes it), arrow keys
// and buttons move between the photos, and focus returns to the photo that was opened.
(function () {
  'use strict';
  var grid = document.querySelector('[data-gallery]');
  var dialog = document.querySelector('[data-lightbox]');
  if (!grid || !dialog || typeof dialog.showModal !== 'function') return;

  var links = Array.prototype.slice.call(grid.querySelectorAll('.gallery-link'));
  var image = dialog.querySelector('.lightbox-image');
  var caption = dialog.querySelector('.lightbox-caption');
  var counter = dialog.querySelector('.lightbox-counter');
  var prev = dialog.querySelector('[data-lightbox-prev]');
  var next = dialog.querySelector('[data-lightbox-next]');
  var counterText = dialog.getAttribute('data-counter') || '{0} / {1}';
  var current = 0;
  var opener = null;

  function show(index) {
    current = (index + links.length) % links.length;
    var link = links[current];
    var srcset = link.getAttribute('data-srcset');
    if (srcset) image.setAttribute('srcset', srcset); else image.removeAttribute('srcset');
    image.src = link.getAttribute('href');
    image.alt = link.getAttribute('data-alt') || '';
    var text = link.getAttribute('data-caption') || '';
    caption.textContent = text;
    caption.hidden = !text;
    counter.textContent = counterText.replace('{0}', String(current + 1)).replace('{1}', String(links.length));
    prev.hidden = next.hidden = links.length < 2;
  }

  links.forEach(function (link, index) {
    link.setAttribute('aria-haspopup', 'dialog');
    link.addEventListener('click', function (event) {
      if (event.ctrlKey || event.metaKey || event.shiftKey || event.button !== 0) return;  // new tab etc.
      event.preventDefault();
      opener = link;
      show(index);
      dialog.showModal();
      dialog.querySelector('[data-lightbox-close]').focus();
    });
  });

  prev.addEventListener('click', function () { show(current - 1); });
  next.addEventListener('click', function () { show(current + 1); });
  dialog.querySelector('[data-lightbox-close]').addEventListener('click', function () { dialog.close(); });
  // A click on the dark backdrop (the dialog itself, not its content) closes it.
  dialog.addEventListener('click', function (event) { if (event.target === dialog) dialog.close(); });
  dialog.addEventListener('keydown', function (event) {
    if (event.key === 'ArrowLeft') { event.preventDefault(); show(current - 1); }
    else if (event.key === 'ArrowRight') { event.preventDefault(); show(current + 1); }
  });
  dialog.addEventListener('close', function () {
    image.removeAttribute('src');
    image.removeAttribute('srcset');
    if (opener) links[current].focus();   // back to the photo now shown (where the visitor left off)
  });
})();
