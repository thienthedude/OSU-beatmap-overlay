// Official osu-web continuous gamma-2.2 star rating difficulty spectrum
const STAR_DOMAIN = [0.1, 1.25, 2.0, 2.5, 3.3, 4.2, 4.9, 5.8, 6.7, 7.7, 9.0];
const STAR_RANGE: [number, number, number][] = [
  [0x42, 0x90, 0xfb], // #4290FB
  [0x4f, 0xc0, 0xff], // #4FC0FF
  [0x4f, 0xff, 0xd5], // #4FFFD5
  [0x7c, 0xff, 0x4f], // #7CFF4F
  [0xf6, 0xf0, 0x5c], // #F6F05C
  [0xff, 0x80, 0x68], // #FF8068
  [0xff, 0x3c, 0x71], // #FF3C71
  [0x65, 0x63, 0xde], // #6563DE
  [0x18, 0x15, 0x8e], // #18158E
  [0x14, 0x13, 0x1e], // near-black 7.7★+
  [0x10, 0x10, 0x18], // 9.0★+
];

function gammaLerp(a: number, b: number, t: number): number {
  const ga = Math.pow(a / 255, 2.2);
  const gb = Math.pow(b / 255, 2.2);
  const res = Math.pow(ga + (gb - ga) * t, 1 / 2.2) * 255;
  return Math.round(Math.max(0, Math.min(255, res)));
}

export function getStarColor(stars: number): { bg: string; text: string; isDarkStar: boolean } {
  const s = Math.max(0.1, stars);
  if (s >= 9.0) {
    return { bg: '#101018', text: '#FFD966', isDarkStar: true };
  }

  let i = 0;
  while (i < STAR_DOMAIN.length - 2 && s > STAR_DOMAIN[i + 1]) {
    i++;
  }

  const d0 = STAR_DOMAIN[i];
  const d1 = STAR_DOMAIN[i + 1];
  const t = Math.max(0, Math.min(1, (s - d0) / Math.max(0.001, d1 - d0)));
  const c0 = STAR_RANGE[i];
  const c1 = STAR_RANGE[i + 1];

  const r = gammaLerp(c0[0], c1[0], t);
  const g = gammaLerp(c0[1], c1[1], t);
  const b = gammaLerp(c0[2], c1[2], t);
  const hex = `#${r.toString(16).padStart(2, '0')}${g.toString(16).padStart(2, '0')}${b.toString(16).padStart(2, '0')}`;

  if (s >= 6.5) {
    return { bg: hex, text: '#FFD966', isDarkStar: true };
  }
  if (s >= 5.5) {
    return { bg: hex, text: '#FFFFFF', isDarkStar: false };
  }
  return { bg: hex, text: '#141016', isDarkStar: false };
}

export function getStatusStyle(status: string): { label: string; dotColor: string; className: string } {
  switch (status.toLowerCase()) {
    case 'ranked':
      return {
        label: 'RANKED',
        dotColor: '#b3ff66',
        className: 'bg-lime-400/15 text-lime-300 border-lime-400/40',
      };
    case 'approved':
      return {
        label: 'APPROVED',
        dotColor: '#34d399',
        className: 'bg-emerald-400/15 text-emerald-300 border-emerald-400/40',
      };
    case 'qualified':
      return {
        label: 'QUALIFIED',
        dotColor: '#66ccff',
        className: 'bg-sky-400/15 text-sky-300 border-sky-400/40',
      };
    case 'loved':
      return {
        label: 'LOVED',
        dotColor: '#ff66aa',
        className: 'bg-pink-400/20 text-pink-300 border-pink-400/45',
      };
    case 'pending':
      return {
        label: 'PENDING',
        dotColor: '#ffd966',
        className: 'bg-amber-400/15 text-amber-300 border-amber-400/40',
      };
    case 'wip':
      return {
        label: 'WIP',
        dotColor: '#fb923c',
        className: 'bg-orange-400/15 text-orange-300 border-orange-400/40',
      };
    default:
      return {
        label: 'GRAVEYARD',
        dotColor: '#94a3b8',
        className: 'bg-zinc-500/20 text-zinc-300 border-zinc-400/30',
      };
  }
}

export function getModStyle(mod: string): string {
  switch (mod.toUpperCase()) {
    case 'DT':
    case 'NC':
      return 'bg-violet-500/25 text-violet-200 border-violet-400/45';
    case 'HR':
    case 'PF':
    case 'SD':
      return 'bg-rose-500/25 text-rose-200 border-rose-400/45';
    case 'HD':
    case 'FL':
    case 'FI':
      return 'bg-amber-500/25 text-amber-200 border-amber-400/45';
    case 'EZ':
    case 'HT':
    case 'NF':
    case 'SO':
      return 'bg-emerald-500/20 text-emerald-200 border-emerald-400/40';
    default:
      return 'bg-sky-500/20 text-sky-200 border-sky-400/40';
  }
}

export function formatLength(totalSeconds: number): string {
  const sec = Math.max(0, Math.round(totalSeconds));
  const m = Math.floor(sec / 60);
  const s = sec % 60;
  return `${m}:${s.toString().padStart(2, '0')}`;
}

export function formatCompactNumber(num: number): string {
  if (num >= 1_000_000) return `${(num / 1_000_000).toFixed(1)}M`;
  if (num >= 1_000) return `${(num / 1_000).toFixed(1)}K`;
  return String(num);
}

export function formatBytes(bytes: number): string {
  if (bytes >= 1_048_576) return `${(bytes / 1_048_576).toFixed(1)} MB`;
  if (bytes >= 1_024) return `${(bytes / 1_024).toFixed(0)} KB`;
  return `${bytes} B`;
}
