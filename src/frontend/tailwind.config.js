/** @type {import('tailwindcss').Config} */
export default {
  content: ['./index.html', './src/**/*.{ts,tsx}'],
  theme: {
    extend: {
      fontFamily: {
        sans: ['"Torus"', '"Segoe UI Variable"', '"Segoe UI"', 'Inter', 'system-ui', 'sans-serif'],
      },
      colors: {
        osu: {
          bgDeep: 'hsl(var(--osu-hue) 16% 7% / <alpha-value>)',
          bg: 'hsl(var(--osu-hue) 15% 10% / <alpha-value>)',
          panel: 'hsl(var(--osu-hue) 16% 13% / <alpha-value>)',
          surface: 'hsl(var(--osu-hue) 16% 16% / <alpha-value>)',
          card: 'hsl(var(--osu-hue) 17% 19% / <alpha-value>)',
          cardHover: 'hsl(var(--osu-hue) 19% 23% / <alpha-value>)',
          border: 'hsl(var(--osu-hue) 20% 28% / <alpha-value>)',
          accent: 'hsl(var(--osu-hue) 86% 65% / <alpha-value>)',
          accentHover: 'hsl(var(--osu-hue) 92% 72% / <alpha-value>)',
          accentDim: 'hsl(var(--osu-hue) 80% 58% / 0.18)',
        },
      },
      boxShadow: {
        'osu-shell': '0 24px 80px rgba(0, 0, 0, 0.72), inset 0 1px 0 rgba(255, 255, 255, 0.08)',
        'osu-modal': '0 20px 60px rgba(0, 0, 0, 0.75), inset 0 1px 0 rgba(255, 255, 255, 0.10)',
        'osu-glow': '0 0 22px hsla(var(--osu-hue), 85%, 62%, 0.28)',
      },
      transitionTimingFunction: {
        'osu-out': 'cubic-bezier(0.16, 1, 0.3, 1)',
      },
    },
  },
  plugins: [],
};
