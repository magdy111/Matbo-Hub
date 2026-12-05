// The install step must unpack beside the real folder and only then touch the existing copy.
const fs = require('fs'), path = require('path');
const src = fs.readFileSync(path.join(__dirname, '..', '..', 'src', 'MatboHub.Windows', 'Services', 'InstallService.cs'), 'utf8');
const extract = src.indexOf('ZipFile.ExtractToDirectory(zipPath, staging)');
const del = src.indexOf('Directory.Delete(target, true);');
const problems = [];
if (extract < 0) problems.push('the zip is no longer unpacked into a staging folder');
if (/ExtractToDirectory\(zipPath, target\)/.test(src)) problems.push('the zip is unpacked straight into the live folder');
if (extract >= 0 && del >= 0 && del < extract) problems.push('the existing folder is deleted before the new files are unpacked');
if (problems.length) { console.error('FAIL\n  ' + problems.join('\n  ')); process.exit(1); }
console.log('ok: install unpacks first, then swaps');
