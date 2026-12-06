// For capture-page.csx --script-file. Waits up to ten seconds for the degraded page's migration repair controls
// (#490 step 17), then reports how many "Resume the migration" and "Migrate without a backup" buttons it shows.
// Returns the startup popup's dialog rectangle, so the capture is cropped to the dialog: the reason, the
// Knowledgebase link and the repair controls together. `visible` reports whether the point at the dialog's
// centre belongs to the dialog itself, so a crop that missed it is a reading, not a guess.
const sleep = ms => new Promise(r => setTimeout(r, ms));
const count = t => [...document.querySelectorAll('button')].filter(b => b.textContent.trim() === t).length;
for (let i = 0; i < 40 && count('Resume the migration') === 0; i++) await sleep(250);
const dialog = document.querySelector('.modal .modal-content');
const b = dialog?.getBoundingClientRect();
const atCentre = b ? document.elementFromPoint(b.left + b.width / 2, b.top + b.height / 2) : null;
return {
  resumeButtons: count('Resume the migration'),
  withoutBackupButtons: count('Migrate without a backup'),
  visible: !!atCentre && dialog.contains(atCentre),
  ...(b ? { x: b.left + scrollX, y: b.top + scrollY, width: b.width, height: b.height } : {}),
};
