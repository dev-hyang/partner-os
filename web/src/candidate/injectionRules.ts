/** Reviewer-facing names for the injection rule codes (InjectionRules.cs, ADR-0006 §3). */
const labels: Record<string, string> = {
  hidden_text: 'hidden or invisible text',
  hidden_markup: 'instruction in an HTML comment',
  override_instructions: 'asks to ignore instructions',
  addressed_to_ai: 'addressed to an AI',
  role_marker: 'fake system or assistant line',
  prompt_delimiter: 'tries to close the data block',
  encoded_payload: 'encoded instruction',
};

export function ruleLabel(code: string): string {
  return labels[code] ?? code;
}
