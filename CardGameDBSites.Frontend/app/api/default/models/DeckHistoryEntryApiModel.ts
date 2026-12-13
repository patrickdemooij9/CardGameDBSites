/* generated using openapi-typescript-codegen -- do not edit */
/* istanbul ignore file */
/* tslint:disable */
/* eslint-disable */
import type { DeckCardChangeApiModel } from './DeckCardChangeApiModel';
export type DeckHistoryEntryApiModel = {
    versionNumber: number;
    createdDate: string;
    cardCount: number;
    nameChanged: boolean;
    descriptionChanged: boolean;
    changes: Array<DeckCardChangeApiModel>;
};

