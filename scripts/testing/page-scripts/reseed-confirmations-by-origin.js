// For capture-page.csx --script-file, on any address the container serves: it reads the API and nothing of the
// page. The URL fragment names one file. Counts the active clean-reseed confirmations per origin, so two
// containers can be compared without a document writing down how many files are bundled, and lists which
// entity types the named file's confirmation covers in each origin, as sorted text, so the two can be compared.
const file = decodeURIComponent(location.hash.slice(1));
const items = (await (await fetch('/api/v1/notifications?pageSize=0')).json()).items;
const payloads = items
  .filter(i => i.metadataKind === 'reseedfileapplied' && !i.isDismissed)
  .map(i => JSON.parse(i.metadata));
const of = origin => payloads.filter(p => p.origin === origin);
const named = origin => of(origin).filter(p => p.fileName === file);
const types = origin => named(origin).flatMap(p => p.counts.map(c => c.entityType)).sort().join(', ');
return {
  total: payloads.length,
  system: of('System').length,
  user: of('User').length,
  systemNamed: named('System').length,
  userNamed: named('User').length,
  systemTypes: types('System'),
  userTypes: types('User'),
};
