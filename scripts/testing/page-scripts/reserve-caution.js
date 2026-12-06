// For capture-page.csx --script-file. Waits up to ten seconds for the notifications table, then returns how
// many rows carry the reserve caution and the buttons those rows offer, with the viewport height: a zero
// height would make every element read as off-screen.
// The first cautioned row is scrolled into view and its rectangle returned, so the capture is cropped to that
// row. `visible` reports whether the point at the row's centre belongs to the row itself, so a crop that
// missed it is a reading, not a guess.
const sleep = ms => new Promise(r => setTimeout(r, ms));
let rows = [];
for (let i = 0; i < 40 && rows.length === 0; i++) {
  rows = [...document.querySelectorAll('tbody tr')];
  if (rows.length === 0) await sleep(250);
}
const cautioned = rows.filter(r => r.textContent.includes('comes from the reserve'));
const row = cautioned[0];
let crop = {};
if (row) {
  row.scrollIntoView({ block: 'nearest' });
  await sleep(300);
  const b = row.getBoundingClientRect();
  const atCentre = document.elementFromPoint(b.left + b.width / 2, b.top + b.height / 2);
  crop = { visible: !!atCentre && row.contains(atCentre), x: b.left + scrollX, y: b.top + scrollY, width: b.width, height: b.height };
}
return {
  innerHeight: window.innerHeight,
  rows: rows.length,
  cautioned: cautioned.length,
  buttons: cautioned.flatMap(r => [...r.querySelectorAll('button')].map(b => b.textContent.trim())),
  ...crop,
};
