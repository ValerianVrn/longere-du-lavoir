import type { ImageMetadata } from 'astro';

const files = import.meta.glob<{ default: ImageMetadata }>('../assets/images/*.{jpg,jpeg,png,webp,avif}', { eager: true });
const byPath = new Map(Object.entries(files).map(([file, mod]) => [`/images/${file.split('/').pop()}`, mod.default]));

/**
 * The file behind a content photo: content stores "/images/<file>", the file is in src/assets/images (ADR 0005).
 * Undefined for an empty path; a path with no file fails the build.
 */
export function contentImage(path: string): ImageMetadata | undefined {
  if (!path) return undefined;
  const image = byPath.get(path);
  if (!image) throw new Error(`Photo ${path} not found in web/src/assets/images`);
  return image;
}
