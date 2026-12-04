/** Pure form logic for the Pricing page: draft, validation (catalog keys), and the PUT body. Shared with tests. */
import type { ModelPricingDto } from '../../api';

export interface PricingForm {
  modelId: string;
  inputPerMTok: number | null;
  cachedInputPerMTok: number | null;
  outputPerMTok: number | null;
}

export type PricingProblems = Partial<Record<keyof PricingForm, string>>;

/** A blank form, a copy of a record (duplicate keeps the prices and clears the model id), or the record itself. */
export function toPricingForm(source: ModelPricingDto | null, duplicate = false): PricingForm {
  if (!source) return { modelId: '', inputPerMTok: null, cachedInputPerMTok: null, outputPerMTok: null };
  return {
    modelId: duplicate ? '' : source.modelId,
    inputPerMTok: source.inputPerMTok,
    cachedInputPerMTok: source.cachedInputPerMTok,
    outputPerMTok: source.outputPerMTok,
  };
}

const price = (value: number | null) => value === null || !Number.isFinite(value) || value < 0;

/** Problems as catalog keys; an empty object means the form is valid. Cached input is optional (zero). */
export function validatePricing(form: PricingForm): PricingProblems {
  const problems: PricingProblems = {};
  if (!form.modelId.trim()) problems.modelId = 'errors.detail.Required';
  else if (/\s/.test(form.modelId.trim())) problems.modelId = 'pricing.modelIdSpaces';
  if (price(form.inputPerMTok)) problems.inputPerMTok = 'pricing.priceInvalid';
  if (form.cachedInputPerMTok !== null && price(form.cachedInputPerMTok))
    problems.cachedInputPerMTok = 'pricing.priceInvalid';
  if (price(form.outputPerMTok)) problems.outputPerMTok = 'pricing.priceInvalid';
  return problems;
}

/** The PUT body for a valid form. */
export function toPricingBody(form: PricingForm): ModelPricingDto {
  return {
    modelId: form.modelId.trim(),
    inputPerMTok: form.inputPerMTok ?? 0,
    cachedInputPerMTok: form.cachedInputPerMTok ?? 0,
    outputPerMTok: form.outputPerMTok ?? 0,
  };
}

/** Cost in US dollars of a call with these token counts at these prices. */
export function callCost(p: ModelPricingDto, inputTokens: number, cachedTokens: number, outputTokens: number): number {
  const uncached = Math.max(0, inputTokens - cachedTokens);
  return (uncached * p.inputPerMTok + cachedTokens * p.cachedInputPerMTok + outputTokens * p.outputPerMTok) / 1_000_000;
}
