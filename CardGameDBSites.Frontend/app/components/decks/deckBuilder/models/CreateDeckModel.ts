import type { CardDetailApiModel, RequirementApiModel } from "~/api/default";
import type CreateDeckGroup from "./CreateDeckGroup";
import type CreateDeckSlot from "./CreateDeckSlot";
import { GetInvalidRequirements, IsValid } from "~/services/requirements/RequirementService";
import CreateDeckValidation from "./CreateDeckValidation";
import type { CreateDeckValidationItem } from "./CreateDeckValidationItem";
import type { DeckCard } from "../DeckBuilderModels";

function copyGroupCards(from: CreateDeckGroup[], to: CreateDeckGroup[]) {
  from.forEach((group) => {
    const targetGroup = to.find((target) => target.id === group.id);
    group.slots.forEach((slot) => {
      const targetSlot = targetGroup?.slots.find(
        (target) => target.id === slot.id,
      );
      slot.cardGroups
        .flatMap((cardGroup) => cardGroup.cards)
        .forEach((deckCard) => {
          const copied = targetSlot?.addCard(deckCard.card, deckCard.amount);
          copied?.children.forEach((childSlot, index) => {
            deckCard.children[index]?.cardGroups
              .flatMap((cardGroup) => cardGroup.cards)
              .forEach((child) => childSlot.addCard(child.card, child.amount));
          });
        });
    });
  });
}

export class CreateDeckModel {
  id?: number;
  name?: string;
  description?: string;
  typeId?: number;
  overwriteAmount?: number;
  requirements: RequirementApiModel[] = [];
  groups: CreateDeckGroup[] = [];

  hasSideboard: boolean = false;
  sideboardSlot: CreateDeckSlot | undefined;
  sideboardGroups: CreateDeckGroup[] = [];

  pickDefaultName(
    defaultNames: string[] | undefined,
    random: () => number = Math.random,
  ) {
    if (this.name || !defaultNames || defaultNames.length === 0) {
      return;
    }
    const index = Math.floor(random() * defaultNames.length);
    this.name = defaultNames[index];
  }

  moveCard(
    fromSlot: CreateDeckSlot,
    toSlot: CreateDeckSlot,
    card: CardDetailApiModel,
  ) {
    if (!toSlot || !fromSlot) {
      return;
    }

    fromSlot.removeCard(card);
    toSlot.addCard(card);
  }

  getSlotsForCard(card: CardDetailApiModel) {
    const slots: CreateDeckSlot[] = [];
    this.groups.forEach((group) => {
      group.slots.forEach((slot) => {
        if (IsValid([card], slot.requirements, true)) {
          slots.push(slot);
        }
        // Also check child slots of cards already in this slot
        slot.cardGroups.forEach((cardGroup) => {
          cardGroup.cards.forEach((deckCard) => {
            deckCard.children.forEach((childSlot) => {
              if (IsValid([card], childSlot.requirements, true)) {
                slots.push(childSlot);
              }
            });
          });
        });
      });
    });
    if (this.hasSideboard) {
      this.sideboardGroups.forEach((group) => {
        group.slots.forEach((slot) => {
          if (IsValid([card], slot.requirements, true)) {
            slots.push(slot);
          }
        });
      });
    }
    return slots;
  }

  getTotalCardAmount(card: CardDetailApiModel): number {
    let total = 0;
    this.groups.forEach((group) => {
      group.slots.forEach((slot) => {
        total += slot.getCardAmount(card);
      });
    });

    this.sideboardGroups.forEach((group) => {
      group.slots.forEach((slot) => {
        total += slot.getCardAmount(card);
      });
    });
    return total;
  }

  getCardAmountInOtherSlots(
    excludeSlot: CreateDeckSlot,
    card: CardDetailApiModel,
  ): number {
    return this.getTotalCardAmount(card) - excludeSlot.getCardAmount(card);
  }

  getSideboardAmount(): number {
    let amount = 0;
    this.sideboardGroups.forEach((group) => {
      amount += group.getAmount();
    });
    return amount;
  }

  getSideboardMaxAmount() {
    let maxAmount = 0;
    this.sideboardGroups.forEach((group) => {
      maxAmount += group.getMaxAmount();
    });
    return maxAmount;
  }

  getDeckAmount() {
    let amount = 0;
    this.groups.forEach((group) => {
      amount += group.getAmount();
    });
    return amount;
  }

  getDeckMaxAmount() {
    let maxAmount = 0;
    this.groups.forEach((group) => {
      maxAmount += group.getMaxAmount();
    });
    return maxAmount;
  }

  isLegalCard(card: CardDetailApiModel, typeId = this.typeId): boolean {
    if (!typeId) return true;
    const nonLegalDeckTypes = card.nonLegalDeckTypes ?? [];
    return !nonLegalDeckTypes.includes(typeId);
  }

  getCards(): DeckCard[] {
    const allCards: DeckCard[] = [];
    this.groups.forEach((group) => {
      group.slots.forEach((slot) => {
        slot.cardGroups.forEach((cardGroup) => {
          cardGroup.cards.forEach((cardWrapper) => {
            allCards.push(cardWrapper);
          });
        });
      });
    });
    this.sideboardGroups.forEach((group) => {
      group.slots.forEach((slot) => {
        slot.cardGroups.forEach((cardGroup) => {
          cardGroup.cards.forEach((cardWrapper) => {
            allCards.push(cardWrapper);
          });
        });
      });
    });
    return allCards;
  }

  getIllegalCards(typeId = this.typeId): CardDetailApiModel[] {
    return this.getCards()
      .map((card) => card.card)
      .filter((card) => !this.isLegalCard(card, typeId));
  }

  copyFrom(source: CreateDeckModel) {
    this.id = source.id;
    this.name = source.name;
    this.description = source.description;
    copyGroupCards(source.groups, this.groups);
    copyGroupCards(source.sideboardGroups, this.sideboardGroups);
  }

  isLegalDeck(): boolean {
    return this.getIllegalCards().length === 0;
  }

  validate(): CreateDeckValidation {
    var result = new CreateDeckValidation([]);
    this.groups.forEach((group) => {
      result.combine(group.validateGroup());
    });

    const mainCards = this.groups.flatMap((group) => group.getCards());
    GetInvalidRequirements(mainCards, this.requirements, false).forEach((requirement) => {
      result.items.push({
        errorMessage: requirement.errorMessage ?? "Requirement not met",
        showMessage: true,
      });
    });
    return result;
  }
}
