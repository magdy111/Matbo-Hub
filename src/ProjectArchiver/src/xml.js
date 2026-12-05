'use strict';
// Minimal XML parser: elements, attributes, text. Enough for Premiere project files.
function parse(xml) {
  const root = { name: '#root', attrs: {}, children: [], text: '', parent: null };
  let cur = root, i = 0;
  const n = xml.length;
  const unesc = s => s.replace(/&(lt|gt|amp|quot|apos|#\d+|#x[0-9a-fA-F]+);/g, (m, g) =>
    g === 'lt' ? '<' : g === 'gt' ? '>' : g === 'amp' ? '&' : g === 'quot' ? '"' : g === 'apos' ? "'" :
    g[1] === 'x' ? String.fromCodePoint(parseInt(g.slice(2), 16)) : String.fromCodePoint(parseInt(g.slice(1), 10)));
  while (i < n) {
    const lt = xml.indexOf('<', i);
    if (lt < 0) break;
    if (lt > i && cur !== root) cur.text += xml.slice(i, lt);
    if (xml.startsWith('<!--', lt)) { i = xml.indexOf('-->', lt) + 3; continue; }
    if (xml.startsWith('<![CDATA[', lt)) { const e = xml.indexOf(']]>', lt); cur.text += xml.slice(lt + 9, e); i = e + 3; continue; }
    if (xml[lt + 1] === '?' || xml[lt + 1] === '!') { i = xml.indexOf('>', lt) + 1; continue; }
    const gt = xml.indexOf('>', lt);
    if (xml[lt + 1] === '/') { cur = cur.parent || root; i = gt + 1; continue; }
    let body = xml.slice(lt + 1, gt);
    const self = body.endsWith('/');
    if (self) body = body.slice(0, -1);
    const m = /^([^\s/>]+)/.exec(body);
    const el = { name: m[1], attrs: {}, children: [], text: '', parent: cur };
    const re = /([^\s=]+)\s*=\s*("([^"]*)"|'([^']*)')/g; let a;
    body = body.slice(m[0].length);
    while ((a = re.exec(body))) el.attrs[a[1]] = unesc(a[3] !== undefined ? a[3] : a[4]);
    cur.children.push(el);
    if (!self) cur = el;
    i = gt + 1;
  }
  for (const el of (function* walk(e) { yield e; for (const c of e.children) yield* walk(c); })(root)) el.text = unesc(el.text);
  return root;
}
function* walk(e) { yield e; for (const c of e.children) yield* walk(c); }
const child = (e, name) => e.children.find(c => c.name === name);
module.exports = { parse, walk, child };
