const paragraphBreak = /\\r|\r\n?|\n/g;

export function formatAbilityText(content: string) {
  return content.replace(/\|(.*?)\|/g, "<b>$1</b>").replace(paragraphBreak, "<br/><br/>");
}
