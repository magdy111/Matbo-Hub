// The licence list is built from deps.json and the packages' own nuspecs. Fixture check.
const fs = require('fs');
const os = require('os');
const path = require('path');
(async () => {
  const { build } = await import('../../tools/licenses/build.mjs');
  const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'lic-'));
  const pk = path.join(tmp, 'pk');
  const mk = (id, ver, nuspecLicense, extra) => {
    const d = path.join(pk, id.toLowerCase(), ver);
    fs.mkdirSync(d, { recursive: true });
    fs.writeFileSync(path.join(d, id.toLowerCase() + '.nuspec'),
      `<package><metadata><id>${id}</id><version>${ver}</version><authors>Someone</authors>` +
      `<copyright>Copyright (c) 2020 Someone Inc.</copyright>${nuspecLicense}</metadata></package>`);
    if (extra) fs.writeFileSync(path.join(d, extra[0]), extra[1]);
  };
  mk('Pkg.File', '1.0.0', '<license type="file">license.txt</license>', ['license.txt', 'OWN TEXT']);
  mk('Pkg.Mit', '2.0.0', '<license type="expression">MIT</license>');
  mk('Pkg.Apache', '3.0.0', '<license type="expression">Apache-2.0</license>');
  mk('Pkg.Odd', '1.0.0', '<license type="expression">GPL-3.0-only</license>');
  mk('Pkg.None', '1.0.0', '<licenseUrl>https://example.invalid/l</licenseUrl>');
  const deps = (names) => {
    const libraries = { 'MatboHub/1.0.0': { type: 'project' } };
    for (const n of names) libraries[n] = { type: 'package' };
    const f = path.join(tmp, 'deps.json');
    fs.writeFileSync(f, JSON.stringify({ libraries }));
    return f;
  };
  const texts = path.join(__dirname, '..', '..', 'tools', 'licenses', 'texts');
  const problems = [];
  const good = build(deps(['Pkg.File/1.0.0', 'Pkg.Mit/2.0.0', 'Pkg.Apache/3.0.0']), pk, texts);
  if (good.problems.length) problems.push('good set reported problems: ' + good.problems.join('; '));
  if (good.packages.length !== 3) problems.push('project entries must be skipped and packages kept');
  const by = Object.fromEntries(good.packages.map(p => [p.id, p]));
  if (by['Pkg.File'].text !== 'OWN TEXT') problems.push('a package licence file is not used as shipped');
  if (!/Copyright \(c\) 2020 Someone Inc\./.test(by['Pkg.Mit'].text) || /\{COPYRIGHT\}/.test(by['Pkg.Mit'].text)) problems.push('MIT text lacks the package copyright line');
  if (!/Apache License/.test(by['Pkg.Apache'].text)) problems.push('Apache text missing');
  const bad = build(deps(['Pkg.Odd/1.0.0', 'Pkg.None/1.0.0', 'Pkg.Missing/9.9.9']), pk, texts);
  if (bad.problems.length !== 3) problems.push('an unresolvable licence must be reported, got ' + bad.problems.length);
  if (problems.length) { console.error('FAIL\n  ' + problems.join('\n  ')); process.exit(1); }
  console.log('ok: licence list built from deps.json and nuspecs, unresolved licences stop the build');
})();
