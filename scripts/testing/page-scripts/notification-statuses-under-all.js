// For capture-page.csx --script-file, on /notifications. Switches the filter to All and returns the status
// (and, where a row carries one, the line saying how it was resolved) of every row whose text contains the URL fragment (#conflicting-1.json%20was%20reseeded,%20but; a file name
// alone also matches the confirmations naming that file), in alphabetical order, so the answer does not depend on which row the page lists first. The filter button is clicked until it reads as
// selected, since a click issued before the Blazor circuit connects is swallowed.
const sleep = ms => new Promise(r => setTimeout(r, ms));
const text = decodeURIComponent(location.hash.slice(1));
const all = () => [...document.querySelectorAll('[role=group] button')].find(b => b.textContent.trim() === 'All');
const selected = () => all()?.className.includes('btn-primary') ?? false;
for (let i = 0; i < 20 && !selected(); i++) { all()?.click(); await sleep(500); }
await sleep(1000);
const rows = [...document.querySelectorAll('table.table > tbody > tr')].filter(r => r.textContent.includes(text));
return {
  allSelected: selected(),
  rows: rows.length,
  statuses: rows.map(r => r.children[4].textContent.trim()).sort().join(', '),
  resolutions: rows.map(r => r.querySelector('.notification-resolution')?.textContent.trim()).filter(Boolean).sort().join(', '),
};
