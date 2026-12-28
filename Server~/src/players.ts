// A player is a random id plus a signature made with the server's key, so no player table is needed.

const encoder = new TextEncoder();

export async function createPlayer(key: string): Promise<{ playerId: string; token: string }> {
  const playerId = crypto.randomUUID();
  const signature = await crypto.subtle.sign("HMAC", await importKey(key), encoder.encode(playerId));
  return { playerId, token: `${playerId}.${toHex(signature)}` };
}

/** Returns the player's id, or undefined if the request has no valid token. */
export async function readPlayer(request: Request, key: string): Promise<string | undefined> {
  const match = /^Bearer ([0-9a-f-]{36})\.([0-9a-f]{64})$/.exec(request.headers.get("Authorization") ?? "");
  if (!match) return undefined;
  const signature = Uint8Array.from(match[2].match(/../g)!, (byte) => parseInt(byte, 16));
  const valid = await crypto.subtle.verify("HMAC", await importKey(key), signature, encoder.encode(match[1]));
  return valid ? match[1] : undefined;
}

function importKey(key: string): Promise<CryptoKey> {
  if (!key) throw new Error("PLAYER_KEY is not set.");
  return crypto.subtle.importKey("raw", encoder.encode(key), { name: "HMAC", hash: "SHA-256" }, false, ["sign", "verify"]);
}

function toHex(bytes: ArrayBuffer): string {
  return Array.from(new Uint8Array(bytes), (byte) => byte.toString(16).padStart(2, "0")).join("");
}

/** A name that is safe to show: no control or invisible characters, 1 to 20 characters. */
export function cleanName(value: unknown): string {
  if (typeof value !== "string") return "Player";
  const name = value.normalize("NFC").replace(/[\p{C}\p{Zl}\p{Zp}]/gu, "").trim();
  return [...name].slice(0, 20).join("") || "Player";
}
