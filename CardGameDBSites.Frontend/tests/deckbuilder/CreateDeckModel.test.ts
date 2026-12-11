import { describe, it, expect } from "vitest";
import { CreateDeckModel } from "~/components/decks/deckBuilder/models/CreateDeckModel";
import CreateDeckGroup from "~/components/decks/deckBuilder/models/CreateDeckGroup";
import CreateDeckSlot from "~/components/decks/deckBuilder/models/CreateDeckSlot";
import CreateDeckCardGroup from "~/components/decks/deckBuilder/models/CreateDeckCardGroup";
import { FixedDeckAmountConfig } from "~/components/decks/deckBuilder/models/CreateDeckSlotAmount";
import { RestrictionType, type CardDetailApiModel } from "~/api/default";

function makeCard(
  id: number,
  attributes: Record<string, Array<string>> = {},
  nonLegalDeckTypes: number[] = [],
  allowedChildren: number[] = [],
  maxChildren: number = 0,
): CardDetailApiModel {
  return { baseId: id, displayName: `Card ${id}`, attributes, nonLegalDeckTypes, allowedChildren, maxChildren };
}

function makeGroupWithSlot(
  slotId: number,
  cards: { card: CardDetailApiModel; amount: number }[] = [],
  maxAmount = 10,
  minCards = 0,
): CreateDeckGroup {
  const group = new CreateDeckGroup();
  const slot = new CreateDeckSlot(slotId, `Slot ${slotId}`);
  slot.maxCardAmount = new FixedDeckAmountConfig(maxAmount);
  slot.minCards = minCards;
  const cardGroup = new CreateDeckCardGroup("Default");
  cards.forEach(({ card, amount }) => {
    cardGroup.cards.push({ card, amount, allowRemoval: true, children: [] });
  });
  slot.cardGroups.push(cardGroup);
  group.slots.push(slot);
  return group;
}

// Mirrors useSite: sideboardGroups is the source of truth, sideboardSlot just points at the first slot.
function attachSideboard(
  deck: CreateDeckModel,
  cards: { card: CardDetailApiModel; amount: number }[] = [],
  maxAmount = 15,
): CreateDeckSlot {
  const group = makeGroupWithSlot(99, cards, maxAmount);
  deck.sideboardGroups.push(group);
  deck.sideboardSlot = group.slots[0];
  deck.hasSideboard = true;
  return deck.sideboardSlot!;
}

describe("CreateDeckModel", () => {
  describe("pickDefaultName", () => {
    it("sets a default name when no name exists", () => {
      const deck = new CreateDeckModel();
      deck.pickDefaultName(["Alpha", "Beta"], () => 0.6);
      expect(deck.name).toBe("Beta");
    });

    it("does not overwrite an existing name", () => {
      const deck = new CreateDeckModel();
      deck.name = "Existing";
      deck.pickDefaultName(["Alpha"], () => 0);
      expect(deck.name).toBe("Existing");
    });
  });

  describe("getDeckAmount", () => {
    it("returns 0 for an empty deck", () => {
      const deck = new CreateDeckModel();
      expect(deck.getDeckAmount()).toBe(0);
    });

    it("returns total amount across all groups and slots", () => {
      const deck = new CreateDeckModel();
      deck.groups.push(makeGroupWithSlot(1, [{ card: makeCard(1), amount: 2 }]));
      deck.groups.push(makeGroupWithSlot(2, [{ card: makeCard(2), amount: 3 }]));
      expect(deck.getDeckAmount()).toBe(5);
    });
  });

  describe("getDeckMaxAmount", () => {
    it("returns 0 for an empty deck", () => {
      const deck = new CreateDeckModel();
      expect(deck.getDeckMaxAmount()).toBe(0);
    });

    it("returns the sum of all group max amounts", () => {
      const deck = new CreateDeckModel();
      deck.groups.push(makeGroupWithSlot(1, [], 5));
      deck.groups.push(makeGroupWithSlot(2, [], 3));
      expect(deck.getDeckMaxAmount()).toBe(8);
    });
  });

  describe("isLegalCard", () => {
    it("returns true when typeId is not set", () => {
      const deck = new CreateDeckModel();
      const card = makeCard(1, {}, [1, 2]);
      expect(deck.isLegalCard(card)).toBe(true);
    });

    it("returns true when typeId is set and the card is not in the nonLegalDeckTypes list", () => {
      const deck = new CreateDeckModel();
      deck.typeId = 3;
      const card = makeCard(1, {}, [1, 2]);
      expect(deck.isLegalCard(card)).toBe(true);
    });

    it("returns false when typeId is set and the card is in the nonLegalDeckTypes list", () => {
      const deck = new CreateDeckModel();
      deck.typeId = 1;
      const card = makeCard(1, {}, [1, 2]);
      expect(deck.isLegalCard(card)).toBe(false);
    });
  });

  describe("getCards", () => {
    it("returns an empty array for a deck with no cards", () => {
      const deck = new CreateDeckModel();
      deck.groups.push(makeGroupWithSlot(1, []));
      expect(deck.getCards()).toEqual([]);
    });

    it("returns all DeckCard entries from all groups", () => {
      const deck = new CreateDeckModel();
      const card1 = makeCard(1);
      const card2 = makeCard(2);
      deck.groups.push(makeGroupWithSlot(1, [{ card: card1, amount: 1 }]));
      deck.groups.push(makeGroupWithSlot(2, [{ card: card2, amount: 2 }]));
      const deckCards = deck.getCards();
      expect(deckCards).toHaveLength(2);
      expect(deckCards[0].card).toBe(card1);
      expect(deckCards[1].card).toBe(card2);
    });
  });

  describe("getIllegalCards", () => {
    it("returns an empty array when all cards are legal", () => {
      const deck = new CreateDeckModel();
      deck.typeId = 1;
      const card = makeCard(1, {}, [2]);
      deck.groups.push(makeGroupWithSlot(1, [{ card, amount: 1 }]));
      expect(deck.getIllegalCards()).toEqual([]);
    });

    it("returns the illegal cards when some cards are not legal for the deck type", () => {
      const deck = new CreateDeckModel();
      deck.typeId = 1;
      const legalCard = makeCard(1, {}, [2]);
      const illegalCard = makeCard(2, {}, [1]);
      deck.groups.push(makeGroupWithSlot(1, [
        { card: legalCard, amount: 1 },
        { card: illegalCard, amount: 1 },
      ]));
      const illegal = deck.getIllegalCards();
      expect(illegal).toHaveLength(1);
      expect(illegal[0]).toBe(illegalCard);
    });
  });

  describe("isLegalDeck", () => {
    it("returns true when there are no illegal cards", () => {
      const deck = new CreateDeckModel();
      deck.typeId = 1;
      const card = makeCard(1, {}, [2]);
      deck.groups.push(makeGroupWithSlot(1, [{ card, amount: 1 }]));
      expect(deck.isLegalDeck()).toBe(true);
    });

    it("returns false when there is at least one illegal card", () => {
      const deck = new CreateDeckModel();
      deck.typeId = 1;
      const illegalCard = makeCard(1, {}, [1]);
      deck.groups.push(makeGroupWithSlot(1, [{ card: illegalCard, amount: 1 }]));
      expect(deck.isLegalDeck()).toBe(false);
    });
  });

  describe("validate", () => {
    it("returns a valid result when the deck satisfies all requirements", () => {
      const deck = new CreateDeckModel();
      deck.groups.push(makeGroupWithSlot(1, [{ card: makeCard(1), amount: 1 }], 4, 0));
      expect(deck.validate().isValid()).toBe(true);
    });

    it("returns an invalid result when a slot does not meet minimum card requirement", () => {
      const deck = new CreateDeckModel();
      deck.groups.push(makeGroupWithSlot(1, [], 4, 2)); // minCards = 2, actual = 0
      expect(deck.validate().isValid()).toBe(false);
    });

    it("returns a combined validation across multiple groups", () => {
      const deck = new CreateDeckModel();
      deck.groups.push(makeGroupWithSlot(1, [], 4, 1)); // invalid
      deck.groups.push(makeGroupWithSlot(2, [], 4, 1)); // invalid
      const validation = deck.validate();
      expect(validation.isValid()).toBe(false);
      expect(validation.items.length).toBeGreaterThanOrEqual(2);
    });

    it("reports deck-level requirements across groups", () => {
      const deck = new CreateDeckModel();
      deck.requirements = [{
        alias: "UniqueValue",
        restrictionType: RestrictionType.HARD,
        errorMessage: "Each character can only be used once",
        config: { ability: "UniqueName" },
      }];
      deck.groups.push(makeGroupWithSlot(1, [{ card: makeCard(1, { UniqueName: ["Ahsoka Tano"] }), amount: 1 }]));
      deck.groups.push(makeGroupWithSlot(2, [{ card: makeCard(2, { UniqueName: ["Ahsoka Tano"] }), amount: 1 }]));

      const validation = deck.validate();

      expect(validation.isValid()).toBe(false);
      expect(validation.items.map((item) => item.errorMessage)).toContain("Each character can only be used once");
    });

    it("ignores the sideboard for deck-level requirements", () => {
      const deck = new CreateDeckModel();
      deck.requirements = [{
        alias: "UniqueValue",
        restrictionType: RestrictionType.HARD,
        config: { ability: "UniqueName" },
      }];
      deck.groups.push(makeGroupWithSlot(1, [{ card: makeCard(1, { UniqueName: ["Ahsoka Tano"] }), amount: 1 }]));
      attachSideboard(deck, [{ card: makeCard(2, { UniqueName: ["Ahsoka Tano"] }), amount: 1 }]);

      expect(deck.validate().isValid()).toBe(true);
    });
  });

  describe("getSlotsForCard", () => {
    it("returns slots that satisfy the slot's requirements for the given card", () => {
      const deck = new CreateDeckModel();
      const group = new CreateDeckGroup();
      const slot = new CreateDeckSlot(1, "Heroes");
      slot.maxCardAmount = new FixedDeckAmountConfig(4);
      slot.requirements = [
        {
          alias: "EqualValue",
          config: { ability: "Faction", values: ["Fire"] },
          restrictionType: "Hard" as any,
        },
      ];
      slot.cardGroups.push(new CreateDeckCardGroup("Default"));
      group.slots.push(slot);
      deck.groups.push(group);

      const fireCard = makeCard(1, { Faction: ["Fire"] });
      const waterCard = makeCard(2, { Faction: ["Water"] });

      expect(deck.getSlotsForCard(fireCard)).toContain(slot);
      expect(deck.getSlotsForCard(waterCard)).not.toContain(slot);
    });

    it("includes the sideboard slot for cards that pass sideboard requirements", () => {
      const deck = new CreateDeckModel();
      const sideboardSlot = attachSideboard(deck);

      const card = makeCard(1);
      const slots = deck.getSlotsForCard(card);
      expect(slots).toContain(sideboardSlot);
    });

    it("does not include the sideboard slot when hasSideboard is false", () => {
      const deck = new CreateDeckModel();
      const sideboardSlot = attachSideboard(deck);
      deck.hasSideboard = false;

      const card = makeCard(1);
      expect(deck.getSlotsForCard(card)).not.toContain(sideboardSlot);
    });
  });

  describe("getTotalCardAmount", () => {
    it("returns 0 when the card is in no slots", () => {
      const deck = new CreateDeckModel();
      deck.groups.push(makeGroupWithSlot(1, []));
      const card = makeCard(1);
      expect(deck.getTotalCardAmount(card)).toBe(0);
    });

    it("sums amounts across all groups and slots", () => {
      const deck = new CreateDeckModel();
      const card = makeCard(1);
      deck.groups.push(makeGroupWithSlot(1, [{ card, amount: 2 }]));
      deck.groups.push(makeGroupWithSlot(2, [{ card, amount: 1 }]));
      expect(deck.getTotalCardAmount(card)).toBe(3);
    });

    it("includes sideboard card amounts", () => {
      const deck = new CreateDeckModel();
      const card = makeCard(1);
      deck.groups.push(makeGroupWithSlot(1, [{ card, amount: 2 }]));
      attachSideboard(deck, [{ card, amount: 1 }]);

      expect(deck.getTotalCardAmount(card)).toBe(3);
    });
  });

  describe("getCardAmountInOtherSlots", () => {
    it("returns the count in all slots except the given one", () => {
      const deck = new CreateDeckModel();
      const card = makeCard(1);
      const group = makeGroupWithSlot(1, [{ card, amount: 2 }]);
      deck.groups.push(group);
      const mainSlot = group.slots[0];
      const sideboardSlot = attachSideboard(deck, [{ card, amount: 1 }]);

      // Excluding mainSlot: only sideboard has 1
      expect(deck.getCardAmountInOtherSlots(mainSlot, card)).toBe(1);
      // Excluding sideboard: only mainSlot has 2
      expect(deck.getCardAmountInOtherSlots(sideboardSlot, card)).toBe(2);
    });
  });

  describe("getSideboardAmount", () => {
    it("returns 0 when there is no sideboard slot", () => {
      const deck = new CreateDeckModel();
      expect(deck.getSideboardAmount()).toBe(0);
    });

    it("returns the total amount in the sideboard slot", () => {
      const deck = new CreateDeckModel();
      attachSideboard(deck, [{ card: makeCard(1), amount: 3 }]);
      expect(deck.getSideboardAmount()).toBe(3);
    });
  });

  describe("getCards with sideboard", () => {
    it("includes sideboard cards in getCards result", () => {
      const deck = new CreateDeckModel();
      const card1 = makeCard(1);
      const card2 = makeCard(2);
      deck.groups.push(makeGroupWithSlot(1, [{ card: card1, amount: 1 }]));
      attachSideboard(deck, [{ card: card2, amount: 2 }]);

      const allCards = deck.getCards();
      expect(allCards).toHaveLength(2);
      expect(allCards.map(c => c.card)).toContain(card1);
      expect(allCards.map(c => c.card)).toContain(card2);
    });
  });

  describe("getSlotsForCard with child slots", () => {
    it("includes a child slot when the card is in the parent's allowedChildren", () => {
      const deck = new CreateDeckModel();
      const group = new CreateDeckGroup();
      const slot = new CreateDeckSlot(1, "Heroes");
      slot.maxCardAmount = new FixedDeckAmountConfig(4);
      slot.requirements = [];
      const cardGroup = new CreateDeckCardGroup("Default");
      slot.cardGroups.push(cardGroup);
      group.slots.push(slot);
      deck.groups.push(group);

      // Add a parent card with allowedChildren [20]
      const parentCard = makeCard(1, {}, [], [20], 1);
      slot.addCard(parentCard);

      // The child slot should now exist on the parent's DeckCard
      const deckCard = cardGroup.cards[0];
      expect(deckCard.children).toHaveLength(1);
      const childSlot = deckCard.children[0];

      // A valid child card (id=20) should be in the child slot
      const validChild = makeCard(20);
      const slots = deck.getSlotsForCard(validChild);
      expect(slots).toContain(childSlot);

      // An invalid child card (id=99, not in allowedChildren) should not be in the child slot
      const invalidChild = makeCard(99);
      const slotsForInvalid = deck.getSlotsForCard(invalidChild);
      expect(slotsForInvalid).not.toContain(childSlot);
    });
  });

  describe("getTotalCardAmount with child slots", () => {
    it("does count cards in child slots towards the total", () => {
      const deck = new CreateDeckModel();
      const group = new CreateDeckGroup();
      const slot = new CreateDeckSlot(1, "Heroes");
      slot.maxCardAmount = new FixedDeckAmountConfig(4);
      slot.requirements = [];
      const cardGroup = new CreateDeckCardGroup("Default");
      slot.cardGroups.push(cardGroup);
      group.slots.push(slot);
      deck.groups.push(group);

      const parentCard = makeCard(1, {}, [], [20], 2);
      slot.addCard(parentCard);

      const childCard = makeCard(20);
      const childSlot = cardGroup.cards[0].children[0];
      childSlot.addCard(childCard);

      expect(deck.getTotalCardAmount(childCard)).toBe(1);
    });
  });
});

describe("CreateDeckModel conversion", () => {
  function makeDeck(typeId: number, cards: { card: CardDetailApiModel; amount: number }[] = []) {
    const deck = new CreateDeckModel();
    deck.typeId = typeId;
    const group = makeGroupWithSlot(1, cards);
    group.id = 5;
    deck.groups = [group];
    return deck;
  }

  it("getIllegalCards can judge the deck against another format", () => {
    const rotated = makeCard(1, {}, [1]);
    const deck = makeDeck(1, [{ card: rotated, amount: 3 }, { card: makeCard(2), amount: 2 }]);

    expect(deck.getIllegalCards().map((card) => card.baseId)).toEqual([1]);
    expect(deck.getIllegalCards(3)).toEqual([]);
  });

  it("copyFrom keeps the deck identity and its cards", () => {
    const source = makeDeck(1, [{ card: makeCard(1, {}, [1]), amount: 3 }]);
    source.id = 42;
    source.name = "Vader aggro";
    source.description = "Fast";
    const target = makeDeck(3);

    target.copyFrom(source);

    expect(target.typeId).toBe(3);
    expect(target.id).toBe(42);
    expect(target.name).toBe("Vader aggro");
    expect(target.description).toBe("Fast");
    expect(target.getCards().map((card) => [card.card.baseId, card.amount])).toEqual([[1, 3]]);
    expect(target.isLegalDeck()).toBe(true);
  });

  it("copyFrom copies the sideboard", () => {
    const source = makeDeck(1);
    const sideboard = makeGroupWithSlot(2, [{ card: makeCard(7), amount: 2 }]);
    sideboard.id = 99;
    source.sideboardGroups = [sideboard];
    const target = makeDeck(3);
    const targetSideboard = makeGroupWithSlot(2);
    targetSideboard.id = 99;
    target.sideboardGroups = [targetSideboard];

    target.copyFrom(source);

    expect(target.getSideboardAmount()).toBe(2);
  });
});
