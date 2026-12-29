// For capture-page.csx --script-file, on /import-review. Dismisses the first row whose text contains the URL
// fragment (#conflicting.json), then waits up to fifteen seconds for that row to leave the page, which is the
// page itself saying the batch is dealt with. `message` is what the page reads where the table was. Clicks
// until the page reacts, since a click issued before the Blazor circuit connects is swallowed.
const sleep = ms => new Promise(r => setTimeout(r, ms));
const text = decodeURIComponent(location.hash.slice(1));
const row = () => [...document.querySelectorAll('table.table > tbody > tr')].find(r => r.textContent.includes(text));
const button = () => [...(row()?.querySelectorAll('button') ?? [])].find(b => b.textContent.trim() === 'Dismiss');
for (let i = 0; i < 40 && !row(); i++) await sleep(250);
if (!row()) return { found: false };
const offered = button() !== undefined;
for (let i = 0; i < 5 && button(); i++) {
  button().click();
  for (let j = 0; j < 12 && row(); j++) await sleep(250);
}
return {
  found: true,
  offered,
  rowGone: !row(),
  message: [...document.querySelectorAll('p.text-muted')].at(-1)?.textContent.trim() ?? '',
};
