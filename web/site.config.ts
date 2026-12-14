/**
 * Tenant configuration: everything that changes from one business to another and is not
 * edited by the merchant in /admin (ADR 0007). A new client = a new copy of this file, no code change.
 */

export type ThemeKey = 'creperie' | 'gastro' | 'ferme';

export interface ThemeTokens {
  label: string;
  bg: string;
  surface: string;
  ink: string;
  muted: string;
  accent: string;
  onAccent: string;
  soft: string;
  line: string;
  fieldLine: string;
  /** Inline form errors (design/v2), WCAG AA on bg and surface. */
  error: string;
  photo: string;
  headFont: string;
  headWeight: number;
  radius: string;
  /** `color-scheme` for native form controls and scrollbars. */
  scheme: 'light' | 'dark';
}

/** Tokens from design/README.md (validated mockup). */
export const themes: Record<ThemeKey, ThemeTokens> = {
  creperie: {
    label: 'Crêperie',
    bg: '#FBF6EE',
    surface: '#FFFFFF',
    ink: '#22201C',
    muted: '#5E554B',
    accent: '#1F4E79',
    onAccent: '#FFFFFF',
    soft: '#E3ECF5',
    line: '#E4DACB',
    fieldLine: '#8A8175',
    error: '#A3221B',
    photo: '#E2D5C0',
    headFont: "'Bricolage Grotesque', Inter, system-ui, sans-serif",
    headWeight: 700,
    radius: '14px',
    scheme: 'light',
  },
  gastro: {
    label: 'Gastronomique',
    bg: '#141517',
    surface: '#1F2023',
    ink: '#F3EFE7',
    muted: '#B9B2A6',
    accent: '#CDAA6E',
    onAccent: '#16130E',
    soft: '#2A2925',
    line: '#38372F',
    fieldLine: '#8A8478',
    error: '#F2A097',
    photo: '#2E2C28',
    headFont: "'Cormorant Garamond', Georgia, serif",
    headWeight: 600,
    radius: '4px',
    scheme: 'dark',
  },
  ferme: {
    label: 'Ferme',
    bg: '#F2F0E6',
    surface: '#FFFFFF',
    ink: '#1E2A1B',
    muted: '#515C4B',
    accent: '#3D6B33',
    onAccent: '#FFFFFF',
    soft: '#E1E8D6',
    line: '#D8D5C4',
    fieldLine: '#7D8573',
    error: '#A3221B',
    photo: '#D6CEB2',
    headFont: "'Young Serif', Georgia, serif",
    headWeight: 400,
    radius: '10px',
    scheme: 'light',
  },
};

export const siteConfig = {
  /** Must match TENANT_ID of the API. */
  tenantId: 'demo',
  /** Public URL, used for canonical links, link previews and the sitemap. The build's SITE_URL overrides it (dev). */
  url: 'https://longere-du-lavoir.example',
  /** Demo banner and theme switcher. false for a real client. */
  demo: true,
  /** Theme used when the visitor has not picked one (or always, when demo = false). */
  theme: 'creperie' as ThemeKey,
  /** Enabled modules: navigation and home sections follow these flags. */
  modules: {
    tables: true,
    chambres: true,
    paniers: true,
    evenements: true,
  },
} as const;

export type SiteConfig = typeof siteConfig;
