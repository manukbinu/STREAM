/**
 * A new correlation id: 32 lower-case hex characters, which the services accept as they are (letters, digits, `-`, `_`, `.`, up to
 * 64 characters). It travels with the request through the gateway and the services and appears in their logs and in error responses.
 */
export function newCorrelationId(): string {
  const crypto = globalThis.crypto;
  if (typeof crypto?.randomUUID === 'function') {
    return crypto.randomUUID().replaceAll('-', '');
  }

  const bytes = new Uint8Array(16);
  if (typeof crypto?.getRandomValues === 'function') {
    crypto.getRandomValues(bytes);
  } else {
    for (let index = 0; index < bytes.length; index++) {
      bytes[index] = Math.floor(Math.random() * 256);
    }
  }
  return Array.from(bytes, (byte) => byte.toString(16).padStart(2, '0')).join('');
}
