import { describe, it, expect } from "vitest";
import UniqueValueRequirement from "~/services/requirements/UniqueValueRequirement";
import type { CardDetailApiModel } from "~/api/default";

function makeCard(id: number, attributes: Record<string, Array<string>>): CardDetailApiModel {
  return { baseId: id, displayName: `Card ${id}`, attributes };
}

describe("UniqueValueRequirement", () => {
  const requirement = new UniqueValueRequirement();
  const config = { ability: "UniqueName" };

  describe("IsValid", () => {
    it("returns true for an empty card list", () => {
      expect(requirement.IsValid([], config)).toBe(true);
    });

    it("returns true when every value is used once", () => {
      const cards = [makeCard(1, { UniqueName: ["Ahsoka Tano"] }), makeCard(2, { UniqueName: ["Anakin Skywalker"] })];
      expect(requirement.IsValid(cards, config)).toBe(true);
    });

    it("returns false when two cards share a value", () => {
      const cards = [makeCard(1, { UniqueName: ["Ahsoka Tano"] }), makeCard(2, { UniqueName: ["Ahsoka Tano"] })];
      expect(requirement.IsValid(cards, config)).toBe(false);
    });

    it("returns false when one value of a multi-value card is already used", () => {
      const cards = [
        makeCard(1, { UniqueName: ["Baze Malbus", "Chirrut Imwe"] }),
        makeCard(2, { UniqueName: ["Chirrut Imwe"] }),
      ];
      expect(requirement.IsValid(cards, config)).toBe(false);
    });

    it("ignores cards without the attribute", () => {
      const cards = [makeCard(1, {}), makeCard(2, {})];
      expect(requirement.IsValid(cards, config)).toBe(true);
    });
  });

  describe("ToFilters", () => {
    it("returns undefined when no values are used yet", () => {
      expect(requirement.ToFilters([makeCard(1, {})], config)).toBeUndefined();
    });

    it("excludes every value already in the deck", () => {
      const cards = [
        makeCard(1, { UniqueName: ["Baze Malbus", "Chirrut Imwe"] }),
        makeCard(2, { UniqueName: ["Ahsoka Tano"] }),
      ];
      const filter = requirement.ToFilters(cards, config)![0]!.filters![0]!;
      expect(filter.alias).toBe("UniqueName");
      expect(filter.negate).toBe(true);
      expect(filter.values).toEqual(["Baze Malbus", "Chirrut Imwe", "Ahsoka Tano"]);
    });
  });
});
