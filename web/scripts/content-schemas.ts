// Turns the content schemas (src/lib/schemas.ts, ADR 0007) into JSON Schemas for the /admin editor and the API.
//   node scripts/content-schemas.ts         writes api/content-schemas.json (embedded in the API) when it changed,
//                                           after checking every collection has a schema and every field a French label.
//   node scripts/content-schemas.ts --dist  also copies it to dist/admin/schemas.json (after astro build).
// CI fails if the committed api/content-schemas.json differs from what the build writes.
import { mkdirSync, readFileSync, writeFileSync, existsSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { z } from 'astro/zod';
import { contentCollections } from '../src/lib/schemas.ts';

const web = join(dirname(fileURLToPath(import.meta.url)), '..');
const apiFile = join(web, '..', 'api', 'content-schemas.json');

type Json = Record<string, unknown>;

/** Paths of fields with no French label: every object property (and array item object) needs a `title`. */
function missingLabels(schema: Json, path: string, out: string[]): void {
  const props = schema.properties as Record<string, Json> | undefined;
  for (const [name, child] of Object.entries(props ?? {})) {
    const p = path ? `${path}.${name}` : name;
    if (typeof child.title !== 'string' || child.title.trim() === '') out.push(p);
    missingLabels(child, p, out);
  }
  const items = schema.items as Json | undefined;
  if (items) missingLabels(items, `${path}[]`, out);
  for (const option of (schema.anyOf as Json[] | undefined) ?? []) missingLabels(option, path, out);
}

const errors: string[] = [];
const collections: Record<string, Json> = {};
for (const [key, c] of Object.entries(contentCollections)) {
  if (!c.schema) {
    errors.push(`${key}: no schema`);
    continue;
  }
  const schema = z.toJSONSchema(c.schema, { io: 'input', unrepresentable: 'any' }) as Json;
  delete schema.$schema;
  const missing: string[] = [];
  missingLabels(schema, '', missing);
  errors.push(...missing.map((p) => `${key}.${p}: no French label (.meta({ title }))`));
  collections[key] = {
    titre: c.titre,
    type: c.type,
    chemin: `web/src/content/${c.chemin}`,
    ...('resume' in c ? { resume: c.resume } : {}),
    ...('tri' in c ? { tri: c.tri } : {}),
    ...('fixe' in c ? { fixe: c.fixe } : {}),
    schema,
  };
}

if (errors.length > 0) {
  console.error(`content-schemas: ${errors.length} problem(s)\n  ${errors.join('\n  ')}`);
  process.exit(1);
}

const json = `${JSON.stringify({ images: 'web/src/assets/images', collections }, null, 2)}\n`;
if (!existsSync(apiFile) || readFileSync(apiFile, 'utf8') !== json) {
  writeFileSync(apiFile, json);
  console.log('content-schemas: api/content-schemas.json updated (commit it)');
}

if (process.argv.includes('--dist')) {
  const out = join(web, 'dist', 'admin', 'schemas.json');
  mkdirSync(dirname(out), { recursive: true });
  writeFileSync(out, json);
}
console.log(`content-schemas: ${Object.keys(collections).length} collections`);
