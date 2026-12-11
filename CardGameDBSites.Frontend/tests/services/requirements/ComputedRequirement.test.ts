import { describe, it, expect } from "vitest";
import ComputedRequirement from "~/services/requirements/ComputedRequirement";
import type { CardDetailApiModel } from "~/api/default";

function makeUnit(id: number, unitType: string, squadPoints: string): CardDetailApiModel {
  return {
    baseId: id,
    displayName: `Card ${id}`,
    attributes: { "Unit Type": [unitType], "Squad Points": [squadPoints] },
  };
}

function squadPointsConfig(overrides: Record<string, any> = {}) {
  return {
    firstAbilityRequirement: { type: "EqualValue", config: { ability: "Unit Type", values: ["Primary"] } },
    firstAbilityCompute: "Sum",
    firstAbilityValue: "Squad Points",
    comparison: "HigherThan",
    secondAbilityRequirement: { type: "EqualValue", config: { ability: "Unit Type", values: ["Secondary", "Support"] } },
    secondAbilityCompute: "Sum",
    secondAbilityValue: "Squad Points",
    ...overrides,
  };
}

describe("ComputedRequirement", () => {
  const requirement = new ComputedRequirement();

  it("is valid when the squad fits within the primary's budget", () => {
    const cards = [makeUnit(1, "Primary", "7"), makeUnit(2, "Secondary", "4"), makeUnit(3, "Support", "3")];
    expect(requirement.IsValid(cards, squadPointsConfig())).toBe(true);
  });

  it("is invalid when the squad exceeds the primary's budget", () => {
    const cards = [makeUnit(1, "Primary", "7"), makeUnit(2, "Secondary", "5"), makeUnit(3, "Support", "3")];
    expect(requirement.IsValid(cards, squadPointsConfig())).toBe(false);
  });

  it("is valid while one side has no matching cards", () => {
    const cards = [makeUnit(2, "Secondary", "5"), makeUnit(3, "Support", "3")];
    expect(requirement.IsValid(cards, squadPointsConfig())).toBe(true);
  });

  it("counts cards when the compute type is Count", () => {
    const cards = [makeUnit(1, "Primary", "7"), makeUnit(2, "Secondary", "4"), makeUnit(3, "Support", "3")];
    const config = squadPointsConfig({ firstAbilityCompute: "Count", secondAbilityCompute: "Count", comparison: "Equal" });
    expect(requirement.IsValid(cards, config)).toBe(false);
  });

  it("treats non-numeric values as zero", () => {
    const cards = [makeUnit(1, "Primary", "abc"), makeUnit(2, "Secondary", "0")];
    const config = squadPointsConfig({ comparison: "Equal" });
    expect(requirement.IsValid(cards, config)).toBe(true);
  });

  it("matches all cards when a side has no condition", () => {
    const cards = [makeUnit(1, "Primary", "7"), makeUnit(2, "Secondary", "4")];
    const config = squadPointsConfig({ secondAbilityRequirement: undefined, comparison: "LowerThan" });
    expect(requirement.IsValid(cards, config)).toBe(true);
  });

  it("does not add card list filters", () => {
    expect(requirement.ToFilters()).toBeUndefined();
  });
});
