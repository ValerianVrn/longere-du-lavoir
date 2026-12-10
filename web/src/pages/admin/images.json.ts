import type { APIRoute, ImageMetadata } from 'astro';
import { getImage } from 'astro:assets';

/**
 * Thumbnails of the content photos for the /admin editor (backlog J3): "/images/<file>" (as the content stores it,
 * ADR 0005) → a 480 px WebP built by Astro. Photos uploaded since the last build are previewed from the browser.
 * Under /admin, so only the merchant can read it (staticwebapp.config.json).
 */
export const GET: APIRoute = async () => {
  const files = import.meta.glob<{ default: ImageMetadata }>('../../assets/images/*.{jpg,jpeg,png,webp,avif}', { eager: true });
  const map: Record<string, string> = {};
  for (const [file, mod] of Object.entries(files)) {
    const thumb = await getImage({ src: mod.default, width: Math.min(480, mod.default.width), format: 'webp' });
    map[`/images/${file.split('/').pop()}`] = thumb.src;
  }
  return new Response(JSON.stringify(map), { headers: { 'Content-Type': 'application/json' } });
};
