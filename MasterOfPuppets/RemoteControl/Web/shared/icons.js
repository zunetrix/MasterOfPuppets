/** Game icon id -> XIVAPI asset url (ui/icon/<folder>/<id>.tex as png); "" for 0. */
export function iconUrl(iconId) {
    const id = Number(iconId) || 0;
    if (id <= 0) return "";
    const pad = n => String(n).padStart(6, "0");
    return `https://v2.xivapi.com/api/asset?path=ui/icon/${pad(Math.floor(id / 1000) * 1000)}/${pad(id)}.tex&format=png`;
}
