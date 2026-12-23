// For capture-page.csx --script-file. Opens the payload detail of the first notification whose row contains
// the URL fragment, and reads whether the dialog showing it fits the viewport. On /notifications the detail
// is a dialog of its own; in the startup popup it expands in place, so every expander is opened and the
// popup itself is measured. contradicts is true when the dialog is taller than a maximum height it declares.
// Returns no width or height, so the capture is the viewport: a dialog that does not fit is seen not fitting.
const sleep = ms => new Promise(r => setTimeout(r, ms));
await sleep(800);
const text = decodeURIComponent(location.hash.slice(1));
const popup = document.querySelector('.modal');
const root = popup ?? document;
const row = [...root.querySelectorAll('tbody tr')]
  .filter(r => r.querySelector('.notification-body'))
  .find(r => r.textContent.includes(text));
const expanders = [...root.querySelectorAll('details.notification-detail')];
const result = {
  inPopup: popup !== null,
  expanders: expanders.length,
  openButtons: root.querySelectorAll('.notification-detail-open').length,
  allCollapsedAtFirst: expanders.every(e => !e.open),
};
if (popup) expanders.forEach(e => { e.open = true; });
else for (let i = 0; i < 20 && !document.querySelector('.modal'); i++) { row.querySelector('.notification-detail-open').click(); await sleep(500); }
await sleep(500);
const dialog = document.querySelector('.modal-dialog');
const table = popup ? row.querySelector('.notification-detail-table') : dialog.querySelector('.notification-detail-table');
const box = dialog.getBoundingClientRect();
const body = dialog.querySelector('.modal-body');
const declared = getComputedStyle(dialog).maxHeight;
return {
  ...result,
  headings: [...table.querySelectorAll('th')].map(h => h.textContent.trim()).join(' / '),
  // :scope, because in the popup this table is nested in the notification table's own tbody, so a plain
  // 'tbody tr' also matches its heading and total rows.
  detailRows: table.querySelectorAll(':scope > tbody > tr').length,
  listsAnywhere: document.querySelectorAll('.notification-detail ul, .modal-body ul').length,
  viewportHeight: innerHeight,
  dialogHeight: Math.round(box.height),
  withinViewport: box.top >= 0 && box.bottom <= innerHeight,
  bodyScrolls: body.scrollHeight > body.clientHeight,
  headerVisible: dialog.querySelector('.modal-header').getBoundingClientRect().top >= 0,
  footerVisible: dialog.querySelector('.modal-footer').getBoundingClientRect().bottom <= innerHeight,
  declaredMaxHeight: declared,
  contradicts: declared !== 'none' && box.height > parseFloat(declared) + 1,
  usesOldBespokeMarkup: document.querySelector('.notification-detail-dialog, .notification-detail-backdrop') !== null,
};
