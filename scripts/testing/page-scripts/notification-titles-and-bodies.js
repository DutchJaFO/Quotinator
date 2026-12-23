// For capture-page.csx --script-file, on /notifications or the startup popup. Reads every notification row
// of the popup when one is open, otherwise of the page: how many have no title element, and how many break
// the rule that a title is its own element and a body is never empty. emptyBodies is the positive control
// for untitled: without it, a row rendering nothing at all would also count as having no title element.
await new Promise(r => setTimeout(r, 800));
const root = document.querySelector('.modal') ?? document;
const rows = [...root.querySelectorAll('tbody tr')].filter(r => r.querySelector('.notification-body'));
const title = r => r.querySelector('.notification-title')?.textContent.trim();
const body = r => r.querySelector('.notification-body').textContent.trim();
return {
  inPopup: root !== document,
  rows: rows.length,
  untitled: rows.filter(r => !r.querySelector('.notification-title')).length,
  severalTitles: rows.filter(r => r.querySelectorAll('.notification-title').length > 1).length,
  emptyTitles: rows.filter(r => title(r) === '').length,
  titlesInsideBody: rows.filter(r => title(r) && body(r).includes(title(r))).length,
  emptyBodies: rows.filter(r => body(r) === '').length,
};
