// For capture-page.csx --script-file, on /notifications. The URL fragment names a row and one of its options,
// separated by a bar (#The database holds no quotes|Back up, then reseed). Starts the option as
// notification-option-run.js does, then reads what the row shows while the action is still running: the badge,
// its spinner's animation, and every button the row still offers. It returns at that moment, so a document can
// act on a run in progress; a fragment ending in "|settle" waits first, at most 90 seconds, for the spinner to
// go, and adds how many spinners the page then holds.
const sleep = ms => new Promise(r => setTimeout(r, ms));
const [text, option, mode] = decodeURIComponent(location.hash.slice(1)).split('|');
const row = () => [...document.querySelectorAll('tr')].find(r => r.textContent.includes(text));
const btn = t => [...(row()?.querySelectorAll('button') ?? [])].find(b => b.textContent.trim() === t);
for (let i = 0; i < 40 && !row(); i++) await sleep(250);
let tries = 0;
while (!btn('Confirm') && tries++ < 20) { btn(option)?.click(); await sleep(500); }
if (!btn('Confirm')) return { confirmOffered: false };
const buttonsBefore = row().querySelectorAll('button').length;
btn('Confirm').click();
const spinning = () => row()?.querySelector('.badge .spinner-border');
for (let i = 0; i < 20 && !spinning(); i++) await sleep(150);
const spinner = spinning();
const style = spinner ? getComputedStyle(spinner) : null;
const state = {
  confirmOffered: true,
  buttonsBefore,
  badge: row()?.children[4].textContent.trim() ?? '(no row)',
  buttons: [...(row()?.querySelectorAll('button') ?? [])].map(b => b.textContent.trim()),
  animationName: style?.animationName ?? '(no spinner)',
  iterations: style?.animationIterationCount ?? '(no spinner)',
  playState: spinner?.getAnimations()[0]?.playState ?? '(no spinner)',
  spinnerHidden: spinner?.getAttribute('aria-hidden') ?? '(no spinner)',
};
if (mode !== 'settle') return state;
const spinners = () => document.querySelectorAll('.spinner-border').length;
for (let i = 0; i < 180 && spinners() > 0; i++) await sleep(500);
return { ...state, spinnersAfter: spinners() };
