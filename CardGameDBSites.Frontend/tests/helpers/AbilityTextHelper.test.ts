import { describe, it, expect } from "vitest";
import { formatAbilityText } from "~/helpers/AbilityTextHelper";

describe("formatAbilityText", () => {
  it("bolds text between pipes", () => {
    expect(formatAbilityText("|When Played:| Draw a card.")).toBe("<b>When Played:</b> Draw a card.");
  });

  it("turns every literal \\r into a paragraph break", () => {
    expect(formatAbilityText("One.\\rTwo.\\rThree.")).toBe("One.<br/><br/>Two.<br/><br/>Three.");
  });

  it("turns real line breaks into paragraph breaks", () => {
    expect(formatAbilityText("One.\rTwo.\r\nThree.\nFour.")).toBe("One.<br/><br/>Two.<br/><br/>Three.<br/><br/>Four.");
  });

  it("leaves icon tokens for the component to replace", () => {
    expect(formatAbilityText("|Action [1, [tap]]:| Attack.")).toBe("<b>Action [1, [tap]]:</b> Attack.");
  });
});
