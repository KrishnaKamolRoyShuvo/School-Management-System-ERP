import { useEffect, useMemo, useRef, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { ArrowRight, Search, X, type LucideIcon } from 'lucide-react';

export interface CommandPaletteItem {
  to: string;
  labelEn: string;
  labelBn: string;
  groupEn: string;
  groupBn: string;
  icon: LucideIcon;
}

interface CommandPaletteProps {
  open: boolean;
  onClose: () => void;
  items: CommandPaletteItem[];
  language: 'en' | 'bn';
}

/**
 * Quick Jump Command Palette (Ctrl/Cmd + K).
 * Operates strictly over the pre-filtered list of permitted & feature-enabled routes (Zero-Trace safe).
 */
export function CommandPalette({ open, onClose, items, language }: CommandPaletteProps) {
  const navigate = useNavigate();
  const inputRef = useRef<HTMLInputElement>(null);
  const [query, setQuery] = useState('');
  const [selectedIndex, setSelectedIndex] = useState(0);
  const isBn = language === 'bn';

  const filtered = useMemo(() => {
    const q = query.trim().toLowerCase();
    if (!q) return items;
    return items.filter(
      (item) =>
        item.labelEn.toLowerCase().includes(q) ||
        item.labelBn.toLowerCase().includes(q) ||
        item.groupEn.toLowerCase().includes(q) ||
        item.groupBn.toLowerCase().includes(q) ||
        item.to.toLowerCase().includes(q),
    );
  }, [items, query]);

  useEffect(() => {
    if (open) {
      setQuery('');
      setSelectedIndex(0);
      const timer = window.setTimeout(() => inputRef.current?.focus(), 10);
      return () => window.clearTimeout(timer);
    }
    return undefined;
  }, [open]);

  useEffect(() => {
    if (selectedIndex >= filtered.length) {
      setSelectedIndex(Math.max(0, filtered.length - 1));
    }
  }, [filtered.length, selectedIndex]);

  if (!open) return null;

  const handleSelect = (to: string) => {
    navigate(to);
    onClose();
  };

  const handleKeyDown = (e: React.KeyboardEvent) => {
    if (e.key === 'Escape') {
      e.preventDefault();
      onClose();
      return;
    }
    if (e.key === 'ArrowDown') {
      e.preventDefault();
      setSelectedIndex((prev) => (filtered.length > 0 ? (prev + 1) % filtered.length : 0));
      return;
    }
    if (e.key === 'ArrowUp') {
      e.preventDefault();
      setSelectedIndex((prev) => (filtered.length > 0 ? (prev - 1 + filtered.length) % filtered.length : 0));
      return;
    }
    if (e.key === 'Enter' && filtered[selectedIndex]) {
      e.preventDefault();
      handleSelect(filtered[selectedIndex].to);
    }
  };

  return (
    <div
      className="fixed inset-0 z-50 flex items-start justify-center pt-[12vh] px-4"
      role="dialog"
      aria-modal="true"
      aria-label={isBn ? 'দ্রুত নেভিগেশন কমান্ড' : 'Quick navigation command palette'}
      data-testid="command-palette-modal"
    >
      <button
        type="button"
        tabIndex={-1}
        aria-label={isBn ? 'বন্ধ করুন' : 'Close command palette'}
        onClick={onClose}
        className="fixed inset-0 bg-slate-950/60 backdrop-blur-[2px] cursor-default"
      />
      <div className="relative z-10 w-full max-w-lg rounded-lg border border-slate-200 dark:border-slate-700 bg-white dark:bg-[#12151c] shadow-elevated overflow-hidden">
        <div className="flex items-center gap-2.5 border-b border-slate-200 dark:border-slate-800 px-3.5 py-2.5">
          <Search className="h-4 w-4 text-slate-500 dark:text-slate-400 shrink-0" aria-hidden="true" />
          <input
            ref={inputRef}
            type="text"
            data-testid="command-palette-input"
            value={query}
            onKeyDown={handleKeyDown}
            onChange={(e) => {
              setQuery(e.target.value);
              setSelectedIndex(0);
            }}
            placeholder={isBn ? 'মডিউল বা পেজ খুঁজুন... (যেমন: ফি, উপস্থিতি)' : 'Jump to a module or workspace... (e.g. Fees, Attendance)'}
            className="w-full bg-transparent text-sm text-slate-900 dark:text-slate-100 placeholder:text-slate-400 dark:placeholder:text-slate-500 focus:outline-none"
          />
          <button
            type="button"
            aria-label={isBn ? 'বন্ধ করুন' : 'Close'}
            onClick={onClose}
            className="rounded p-1 text-slate-500 hover:bg-slate-100 dark:hover:bg-slate-800 dark:text-slate-400"
          >
            <X className="h-4 w-4" aria-hidden="true" />
          </button>
        </div>

        <div className="max-h-72 overflow-y-auto p-1.5 space-y-0.5">
          {filtered.length === 0 ? (
            <div className="py-8 text-center text-xs text-slate-500 dark:text-slate-400">
              {isBn ? 'কোনো মডিউল পাওয়া যায়নি।' : 'No matching workspace pages found.'}
            </div>
          ) : (
            filtered.map((item, idx) => {
              const Icon = item.icon;
              const isSelected = idx === selectedIndex;
              return (
                <button
                  key={item.to}
                  type="button"
                  data-testid={`command-palette-item-${item.to.replace(/\//g, '') || 'home'}`}
                  onMouseEnter={() => setSelectedIndex(idx)}
                  onClick={() => handleSelect(item.to)}
                  className={`w-full flex items-center justify-between gap-3 rounded-md px-3 py-2 text-left text-sm transition-colors ${
                    isSelected
                      ? 'bg-teal-700 text-white'
                      : 'text-slate-800 dark:text-slate-200 hover:bg-slate-100 dark:hover:bg-slate-800/80'
                  }`}
                >
                  <div className="flex items-center gap-2.5 min-w-0">
                    <Icon className="h-4 w-4 shrink-0" aria-hidden="true" />
                    <span className="font-medium truncate">{isBn ? item.labelBn : item.labelEn}</span>
                    <span
                      className={`text-[11px] px-1.5 py-0.5 rounded ${
                        isSelected
                          ? 'bg-teal-800 text-teal-100'
                          : 'bg-slate-100 dark:bg-slate-800 text-slate-600 dark:text-slate-400'
                      }`}
                    >
                      {isBn ? item.groupBn : item.groupEn}
                    </span>
                  </div>
                  <ArrowRight className="h-3.5 w-3.5 shrink-0 opacity-75" aria-hidden="true" />
                </button>
              );
            })
          )}
        </div>

        <div className="flex items-center justify-between border-t border-slate-200 dark:border-slate-800 bg-slate-50 dark:bg-[#0b0d11] px-3.5 py-2 text-[11px] text-slate-600 dark:text-slate-400">
          <span>↑↓ {isBn ? 'নির্বাচন' : 'Navigate'} · ↵ {isBn ? 'খুলুন' : 'Open'}</span>
          <span>ESC {isBn ? 'বন্ধ' : 'Close'}</span>
        </div>
      </div>
    </div>
  );
}
