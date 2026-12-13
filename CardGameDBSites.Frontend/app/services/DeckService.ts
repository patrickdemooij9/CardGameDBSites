import {
  type CreateSquadPostModel,
  type DeckApiModel,
  type DeckHistoryEntryApiModel,
  type DeckQueryPostModel,
  type PagedResultDeckApiModel,
} from "~/api/default";
import type { CreateDeckModel } from "~/components/decks/deckBuilder/models/CreateDeckModel";
import { DoFetch, DoOptionalServerFetch, DoServerFetch } from "~/helpers/RequestsHelper";

export default class DeckService {
  async get(id: number) {
    const result = await DoOptionalServerFetch<DeckApiModel>(
      "/api/decks/get?id=" + id,
      {
        query: {
          id,
        },
      },
    );
    return result!;
  }

  async getHistory(id: number) {
    return await DoFetch<DeckHistoryEntryApiModel[]>("/api/decks/history", {
      query: { id },
    }).catch(() => []);
  }

  async query(model: DeckQueryPostModel) {
    const result = await DoOptionalServerFetch<PagedResultDeckApiModel>(
      "/api/decks/query",
      {
        method: "POST",
        body: model,
      },
    );
    return result!;
  }

  async post(model: CreateDeckModel, publish: boolean) {
    const modelToPost: CreateSquadPostModel = {
      id: model.id,
      name: model.name,
      description: model.description,
      typeId: model.typeId,
      publish: publish,
      squads: model.groups.map((group) => ({
        id: group.id,
        slots: [
          ...group.slots.map((slot) => ({
            id: slot.id,
            cards: slot.cardGroups
              .flatMap((card) => card.cards)
              .map((key) => ({
                cardId: key.card.baseId!,
                amount: key.amount,
                children: key.children.flatMap((childSlot) =>
                  childSlot.cardGroups
                    .flatMap((card) => card.cards)
                    .map((key) => key.card.baseId!),
                ),
              })),
          })),
        ],
      })),
      sideboardGroups: model.sideboardGroups.map((group) => ({
        id: group.id,
        slots: [
          ...group.slots.map((slot) => ({
            id: slot.id,
            cards: slot.cardGroups
              .flatMap((card) => card.cards)
              .map((key) => ({
                cardId: key.card.baseId!,
                amount: key.amount,
                children: key.children.flatMap((childSlot) =>
                  childSlot.cardGroups
                    .flatMap((card) => card.cards)
                    .map((key) => key.card.baseId!),
                ),
              })),
          })),
        ],
      })),
    };
    const result = DoOptionalServerFetch<number>("/api/deckbuilder/submit", {
      method: "POST",
      body: modelToPost,
    });
    return result;
  }

  async likeDeck(deckId: number) {
    const result = DoServerFetch<boolean>("/api/decks/likeDeck", true, {
      method: "POST",
      body: JSON.stringify(deckId),
    });
    return result!;
  }

  async viewDeck(deckId: number) {
    DoServerFetch<boolean>("/api/decks/viewDeck", true, {
      method: "POST",
      body: JSON.stringify(deckId),
    });
  }

  async deleteDeck(deckId: number) {
    await DoServerFetch(`/api/decks/deleteDeck?deckId=${deckId}`, true, {
      method: "DELETE",
    });
  }
}
