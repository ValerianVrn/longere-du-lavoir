// Checks that .pages.yml and the content files use the same top-level field names, for every
// collection and file declared there. Zod (strict objects) checks content files against the schemas,
// so together they keep schema, CMS and content aligned. No YAML dependency: .pages.yml is written
// in a regular shape (see the file) that this script reads line by line.
import { readFileSync, readdirSync } from 'node:fs';
import { join, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = join(dirname(fileURLToPath(import.meta.url)), '..', '..');
const lines = readFileSync(join(root, '.pages.yml'), 'utf8').split('\n');

/** Collect, for each content entry under `content:`, its path and the names of its top-level fields. */
const entries = [];
let inContent = false;
let current = null;
for (const line of lines) {
  if (/^content:/.test(line)) inContent = true;
  else if (/^\S/.test(line)) inContent = false;
  if (!inContent) continue;
  const entry = line.match(/^ {2}- name: (\S+)/);
  if (entry) {
    current = { name: entry[1], path: '', fields: [] };
    entries.push(current);
    continue;
  }
  if (!current) continue;
  const path = line.match(/^ {4}path: (\S+)/);
  if (path) current.path = path[1];
  // Top-level fields sit at 6 spaces: "      - name: x" or "      - { name: x, ... }".
  const field = line.match(/^ {6}- (?:\{ )?name: ([\w-]+)/);
  if (field) current.fields.push(field[1]);
}

let errors = 0;
for (const e of entries) {
  const full = join(root, e.path);
  const files = e.path.endsWith('.json') ? [full] : readdirSync(full).filter((f) => f.endsWith('.json')).map((f) => join(full, f));
  if (files.length === 0) {
    console.error(`.pages.yml: ${e.name}: no content file in ${e.path}`);
    errors++;
  }
  for (const file of files) {
    const keys = Object.keys(JSON.parse(readFileSync(file, 'utf8')));
    const missing = keys.filter((k) => !e.fields.includes(k));
    const extra = e.fields.filter((k) => !keys.includes(k));
    if (missing.length) console.error(`.pages.yml: ${e.name}: fields in ${file} not editable in Pages CMS: ${missing.join(', ')}`), errors++;
    if (extra.length) console.error(`.pages.yml: ${e.name}: fields declared but absent from ${file}: ${extra.join(', ')}`), errors++;
  }
}
if (errors) process.exit(1);
console.log(`.pages.yml aligned with content files (${entries.length} entries).`);
