export const colors = {
  butter: "Κίτρινο", sage: "Πράσινο", lilac: "Λιλά",
  apricot: "Βερίκοκο", sky: "Γαλάζιο", rose: "Ροζ"
};

export const presets = [
  { id: "shopping", name: "Ψώνια", color: "butter", icon: "shopping", created: 0 },
  { id: "village", name: "Χωριό", color: "sage", icon: "village", created: 0 },
  { id: "personal", name: "Προσωπικά", color: "lilac", icon: "personal", created: 0 },
  { id: "ideas", name: "Ιδέες", color: "apricot", icon: "ideas", created: 0 }
];

export const validKey = key => typeof key === "string" && (key === "pref:visibility" || key === "pref:palette" || /^(book|note|food|recipe):[A-Za-z0-9-]{1,70}$/.test(key) || /^(weight|sweet):\d{4}-\d{2}-\d{2}$/.test(key));
export const validVersion = version => typeof version === "string" &&
  /^\d{16}-[\da-f]{8}(?:-[\da-f]{4}){3}-[\da-f]{12}$/.test(version);

// Optional, small JPEG thumbnail; old food records without a photo remain valid.
export const FOOD_PHOTO_MAX_BYTES = 8192;
export function validFoodPhoto(value) {
  if (value === undefined || value === null) return true;
  if (typeof value !== "string" || value.length > 23 + Math.ceil(FOOD_PHOTO_MAX_BYTES / 3) * 4 || !value.startsWith("data:image/jpeg;base64,/9j/")) return false;
  const encoded = value.slice(23);
  if (!/^[A-Za-z0-9+/]+={0,2}$/.test(encoded) || encoded.length % 4 !== 0) return false;
  const bytes = encoded.length * 3 / 4 - (encoded.endsWith("==") ? 2 : encoded.endsWith("=") ? 1 : 0);
  return bytes >= 4 && bytes <= FOOD_PHOTO_MAX_BYTES;
}

export function validWeight(value) {
  return typeof value === "number" && Number.isFinite(value) && value >= 1 && value <= 700 && Math.abs(value * 10 - Math.round(value * 10)) < 1e-7;
}
export const mealTypes = Object.freeze({breakfast:"Πρωινό",lunch:"Μεσημεριανό",afternoon:"Απογευματινό",dinner:"Βραδινό"});
export const validMeal = value => typeof value === "string" && Object.hasOwn(mealTypes,value);
export function validRecord(key, value) {
  if (!validKey(key)) return false;
  if (value === null) return true;
  const [type, id] = key.split(":");
  if (!value || value.id !== id) return false;
  if (key === "pref:palette") return Object.keys(value).length === 3 &&
    ["background","buttons"].every(k => typeof value[k] === "string" && /^#[0-9a-f]{6}$/i.test(value[k]));
  if (type === "pref") return key === "pref:visibility" && Object.keys(value).length === 4 && ["calendar","food","miniCalendar"].every(k => typeof value[k] === "boolean");
  if (type === "sweet") return Object.keys(value).every(k=>["id","ate","updated","description"].includes(k)) && typeof value.ate === "boolean" &&
    (value.description === undefined || (typeof value.description === "string" && value.description.length <= 300 && (value.ate || value.description === ""))) &&
    !id.startsWith("0000") && Number.isFinite(Date.parse(id)) && new Date(id).toISOString().slice(0,10) === id && Number.isSafeInteger(value.updated);
  if (type === "weight") return Object.keys(value).length === 4 && value.date === id &&
    !id.startsWith("0000") && Number.isFinite(Date.parse(id)) && new Date(id).toISOString().slice(0,10) === id &&
    validWeight(value.kg) && Number.isSafeInteger(value.updated);
  if (type === "book") return typeof value.name === "string" && value.name.trim().length > 0 &&
    value.name.length <= 45 && Object.hasOwn(colors, value.color) && Number.isSafeInteger(value.created);
  if (type === "recipe") return Object.keys(value).every(k=>["id","title","ingredients","instructions","notes","created","updated"].includes(k)) &&
    typeof value.title === "string" && value.title.trim().length > 0 && value.title.length <= 160 &&
    typeof value.ingredients === "string" && value.ingredients.length <= 8000 &&
    typeof value.instructions === "string" && value.instructions.length <= 16000 &&
    typeof value.notes === "string" && value.notes.length <= 4000 &&
    Number.isSafeInteger(value.created) && Number.isSafeInteger(value.updated);
  if (type === "food") return typeof value.name === "string" && value.name.trim().length > 0 &&
    value.name.length <= 300 && typeof value.date === "string" &&
    /^\d{4}-\d\d-\d\d$/.test(value.date) && !value.date.startsWith("0000") &&
    Number.isFinite(Date.parse(value.date)) && new Date(value.date).toISOString().slice(0,10) === value.date &&
    (value.calories === null || Number.isSafeInteger(value.calories) && value.calories >= 0 && value.calories <= 100000) &&
    Number.isSafeInteger(value.created) && Number.isSafeInteger(value.updated) && validFoodPhoto(value.photo) &&
    (value.meal === undefined || validMeal(value.meal));
  const { title, text, kind, items, date, bookId, updated, completed } = value;
  if (completed !== undefined && typeof completed !== "boolean") return false;
  if (typeof title !== "string" || title.length > 160 || typeof text !== "string" || text.length > 20000 ||
      !["text", "list"].includes(kind) || !Array.isArray(items) || items.length > 10000 ||
      typeof bookId !== "string" || (bookId !== "" && !validKey("book:" + bookId)) ||
      !Number.isSafeInteger(updated) || typeof date !== "string") return false;
  if (date && (!/^\d{4}-\d\d-\d\d$/.test(date) || date.startsWith("0000") ||
      !Number.isFinite(Date.parse(date)) || new Date(date).toISOString().slice(0, 10) !== date)) return false;
  let listLength = Math.max(0, items.length - 1);
  for (const item of items) {
    if (!item || typeof item.label !== "string" || typeof item.done !== "boolean") return false;
    listLength += item.label.length;
  }
  return listLength <= 20000;
}

/** Count calendar days, not elapsed local hours (DST does not affect the count). */
export function sweetStreak(entries, today) {
  let first = "", lastSweet = "";
  for (const { id, ate } of entries) {
    if (id > today) continue;
    if (!first || id < first) first = id;
    if (ate && id > lastSweet) lastSweet = id;
  }
  if (!first) return null;
  return (Date.parse(today) - Date.parse(lastSweet || first)) / 86400000 + (lastSweet ? 0 : 1);
}

/** Only days actually marked as having a sweet, within the displayed calendar month. */
export function monthSweets(iso, entries) {
  return [...entries].filter(s=>s.ate===true&&s.id.slice(0,7)===iso.slice(0,7))
    .sort((a,b)=>a.id.localeCompare(b.id));
}
