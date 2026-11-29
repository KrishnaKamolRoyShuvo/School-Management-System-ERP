import fc from 'fast-check';
import { describe, expect, it } from 'vitest';
import {
  formatCurrencyBdt,
  formatDocumentNumber,
  normalizeApiBaseUrl,
  toBanglaDigits,
} from '@sms/shared';

describe('Shared Domain Formatting Property-Based Fuzzing (fast-check)', () => {
  it('PROP_D004_DocumentNumbersNeverContainBanglaDigitsAndAlwaysKeep4CharPrefix', () => {
    const fourUpperArb = fc.stringMatching(/^[A-Z]{4}$/);
    const serialArb = fc.integer({ min: 1, max: 99_999_999 });

    fc.assert(
      fc.property(fourUpperArb, serialArb, (code, serial) => {
        const docNo = formatDocumentNumber(code, serial);
        expect(docNo).toMatch(/^[A-Z]{4}-\d{6,}$/);
        expect(docNo).not.toMatch(/[০-৯]/);
      }),
      { numRuns: 300 },
    );
  });

  it('PROP_D004_BanglaDigitConversionPreservesStringLengthAndReplacesEveryAsciiDigit', () => {
    fc.assert(
      fc.property(fc.integer({ min: 0, max: 1_000_000_000 }), (num) => {
        const ascii = String(num);
        const bangla = toBanglaDigits(num);
        expect(bangla.length).toBe(ascii.length);
        expect(bangla).not.toMatch(/[0-9]/);
        expect(bangla).toMatch(/^[০-৯]+$/);
      }),
      { numRuns: 300 },
    );
  });

  it('PROP_CurrencyFormattingProducesExactTwoDecimalPlacesInBothLanguages', () => {
    fc.assert(
      fc.property(fc.integer({ min: 0, max: 50_000_000 }), (takaCents) => {
        const amount = takaCents / 100;
        const en = formatCurrencyBdt(amount, 'en');
        const bn = formatCurrencyBdt(amount, 'bn');

        expect(en.startsWith('৳ ')).toBe(true);
        expect(bn.startsWith('৳ ')).toBe(true);
        expect(en).toMatch(/\.\d{2}$/);
        expect(bn).toMatch(/\.[০-৯]{2}$/);
        expect(bn).not.toMatch(/[0-9]/);
      }),
      { numRuns: 300 },
    );
  });

  it('PROP_ApiUrlNormalizerAlwaysStripsTrailingSlashes', () => {
    const trailingSlashesArb = fc.integer({ min: 0, max: 10 }).map((n) => '/'.repeat(n));
    fc.assert(
      fc.property(trailingSlashesArb, (slashes) => {
        const normalized = normalizeApiBaseUrl(`https://portal.school.edu.bd${slashes}`);
        expect(normalized).toBe('https://portal.school.edu.bd');
      }),
    );
  });
});
