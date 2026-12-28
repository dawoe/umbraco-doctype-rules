import type { EffectiveRulesTarget } from '../effective/effective-rules-target.js';
import type { PropertyRuleDecision } from '../effective/property-rule-applier.js';
import type { EffectiveRules } from '../rules/types.js';

/** The feature name the decisions of the user group rules have in the applier. */
export const GROUP_RULES_FEATURE = 'Groups';

/** What the rules hide or make read-only for the current user. A tidy-screen feature, not access control. */
export function groupDecisions(rules: EffectiveRules | undefined): {
  decisions: PropertyRuleDecision[];
  containers: string[];
} {
  const decisions = Object.entries(rules?.properties ?? {})
    .filter(([, { hidden, readOnly }]) => hidden || readOnly)
    .map(([propertyKey, { hidden, readOnly }]): PropertyRuleDecision => ({
      propertyKey,
      ...(hidden && { view: false }),
      ...(readOnly && { write: false }),
    }));
  const containers = Object.entries(rules?.containers ?? {})
    .filter(([, { hidden }]) => hidden)
    .map(([containerKey]) => containerKey);

  return { decisions, containers };
}

/** Replaces what an earlier call applied to the target, also without rules. */
export function applyGroupRules(
  rules: EffectiveRules | undefined,
  target: EffectiveRulesTarget,
  onUnsupported: () => void,
): void {
  const { decisions, containers } = groupDecisions(rules);

  target.applier.set(GROUP_RULES_FEATURE, decisions);
  target.applier.removeContainers(GROUP_RULES_FEATURE, containers, { onUnsupported });
}
