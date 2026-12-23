// For capture-page.csx --script-file, on /notifications or /import-review. Takes the incoming value for the
// first row whose text contains the URL fragment (a file name on /import-review; on /notifications the alert's
// own sentence, #conflicting-1.json%20was%20reseeded,%20but, since a confirmation can name the file), then waits up to fifteen seconds for that
// row to leave the page, which is the page itself saying the decision is settled. On /notifications the
// choice sits behind the row's Decide button; on /import-review the row offers it directly. Clicks until the
// page reacts, since a click issued before the Blazor circuit connects is swallowed.
const sleep = ms => new Promise(r => setTimeout(r, ms));
const text = decodeURIComponent(location.hash.slice(1));
const row = () => [...document.querySelectorAll('table.table > tbody > tr')].find(r => r.textContent.includes(text));
const button = label => [...(row()?.querySelectorAll('button') ?? [])].find(b => b.textContent.trim() === label);
for (let i = 0; i < 40 && !row(); i++) await sleep(250);
if (!row()) return { found: false };
const behindDecide = button('Decide') !== undefined;
for (let i = 0; i < 20 && !button('Take incoming'); i++) { button('Decide')?.click(); await sleep(500); }
const offered = button('Take incoming') !== undefined;
for (let i = 0; i < 5 && button('Take incoming'); i++) {
  button('Take incoming').click();
  for (let j = 0; j < 12 && row(); j++) await sleep(250);
}
return { found: true, behindDecide, offered, rowGone: !row() };
