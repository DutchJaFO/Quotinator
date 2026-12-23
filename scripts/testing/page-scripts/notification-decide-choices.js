// For capture-page.csx --script-file, on /notifications. Reads the action buttons of the first row whose text
// contains the URL fragment, clicks Decide, and reads what the row offers then, choosing nothing.
// anyReadsRun covers every row on the page. Clicks until the row reacts, since a click issued before the
// Blazor circuit connects is swallowed.
const sleep = ms => new Promise(r => setTimeout(r, ms));
await sleep(800);
const text = decodeURIComponent(location.hash.slice(1));
const row = () => [...document.querySelectorAll('table.table > tbody > tr')].find(r => r.textContent.includes(text));
const labels = () => [...row().querySelectorAll('button')].map(b => b.textContent.trim());
const anyReadsRun = [...document.querySelectorAll('tbody button')].some(b => b.textContent.trim() === 'Run');
const before = labels().join(', ');
for (let i = 0; i < 20 && labels().includes('Decide'); i++) {
  [...row().querySelectorAll('button')].find(b => b.textContent.trim() === 'Decide').click();
  await sleep(500);
}
return { anyReadsRun, before, after: labels().join(', ') };
