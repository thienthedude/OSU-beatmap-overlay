import React from 'react';

interface ModeIconProps {
  mode: number | null;
  className?: string;
}

export const ModeIcon: React.FC<ModeIconProps> = ({ mode, className = 'w-4 h-4' }) => {
  switch (mode) {
    case 0: // osu!standard
      return (
        <svg viewBox="0 0 24 24" fill="none" className={className}>
          <circle cx="12" cy="12" r="9.5" stroke="currentColor" strokeWidth="2.2" />
          <circle cx="12" cy="12" r="4.2" fill="currentColor" />
        </svg>
      );
    case 1: // osu!taiko
      return (
        <svg viewBox="0 0 24 24" fill="none" className={className}>
          <circle cx="12" cy="12" r="9.5" stroke="currentColor" strokeWidth="2.2" />
          <circle cx="12" cy="12" r="5.5" stroke="currentColor" strokeWidth="1.8" />
          <line x1="12" y1="6.5" x2="12" y2="17.5" stroke="currentColor" strokeWidth="1.8" />
        </svg>
      );
    case 2: // osu!catch
      return (
        <svg viewBox="0 0 24 24" fill="none" className={className}>
          <circle cx="12" cy="12" r="9.5" stroke="currentColor" strokeWidth="2.2" />
          <circle cx="9.5" cy="9.5" r="2.1" fill="currentColor" />
          <circle cx="14.8" cy="12" r="2.1" fill="currentColor" />
          <circle cx="9.5" cy="14.8" r="2.1" fill="currentColor" />
        </svg>
      );
    case 3: // osu!mania
      return (
        <svg viewBox="0 0 24 24" fill="none" className={className}>
          <circle cx="12" cy="12" r="9.5" stroke="currentColor" strokeWidth="2.2" />
          <rect x="7.4" y="9" width="2.2" height="6" rx="1.1" fill="currentColor" />
          <rect x="10.9" y="6.8" width="2.2" height="10.4" rx="1.1" fill="currentColor" />
          <rect x="14.4" y="9" width="2.2" height="6" rx="1.1" fill="currentColor" />
        </svg>
      );
    default: // All modes
      return (
        <svg viewBox="0 0 24 24" fill="none" className={className}>
          <circle cx="12" cy="12" r="9.5" stroke="currentColor" strokeWidth="2" />
          <circle cx="12" cy="12" r="3" stroke="currentColor" strokeWidth="2" />
          <path d="M12 2.5V6M12 18V21.5M2.5 12H6M18 12H21.5" stroke="currentColor" strokeWidth="2" strokeLinecap="round" />
        </svg>
      );
  }
};
