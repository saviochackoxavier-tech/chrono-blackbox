const textEncoder = new TextEncoder();

const MAX_FIELD_LEN = 2048;
const MAX_TICK = 200;

export function isValidHex64(value) {
  return typeof value === 'string' && /^[0-9a-fA-F]{64}$/.test(value);
}

export async function sha256Hex(input) {
  const subtle = globalThis.crypto && globalThis.crypto.subtle;
  if (!subtle) {
    throw new Error('Web Crypto subtle.digest is unavailable.');
  }
  const bytes = textEncoder.encode(input);
  const digest = await subtle.digest('SHA-256', bytes);
  const view = new Uint8Array(digest);
  let out = '';
  for (let i = 0; i < view.length; i++) {
    out += view[i].toString(16).padStart(2, '0');
  }
  return out;
}

export async function computeEntryHash(seq, tick, actorId, eventType, payload, prevHash) {
  const canonical = `${seq}|${tick}|${actorId ?? ''}|${eventType ?? ''}|${payload ?? ''}|${(prevHash ?? '').toLowerCase()}`;
  return sha256Hex(canonical);
}

export async function verifyChain(genesisHash, entries) {
  const result = {
    isValid: false,
    totalEntries: Array.isArray(entries) ? entries.length : 0,
    verifiedEntries: 0,
    firstTamperedSeq: -1,
    chainRootHash: ''
  };

  if (!isValidHex64(genesisHash)) {
    result.firstTamperedSeq = 0;
    return result;
  }

  let expectedPrev = genesisHash.toLowerCase();
  if (!Array.isArray(entries) || entries.length === 0) {
    result.isValid = true;
    result.chainRootHash = expectedPrev;
    return result;
  }

  for (let i = 0; i < entries.length; i++) {
    const entry = entries[i];
    if (
      !entry ||
      !Number.isInteger(entry.seq) ||
      entry.seq !== i ||
      !Number.isInteger(entry.tick) ||
      entry.tick < 0 ||
      entry.tick > MAX_TICK ||
      typeof entry.actorId !== 'string' ||
      entry.actorId.length > MAX_FIELD_LEN ||
      typeof entry.eventType !== 'string' ||
      entry.eventType.length === 0 ||
      entry.eventType.length > MAX_FIELD_LEN ||
      typeof entry.payload !== 'string' ||
      entry.payload.length > MAX_FIELD_LEN ||
      !isValidHex64(entry.prevHash) ||
      !isValidHex64(entry.hash)
    ) {
      result.firstTamperedSeq = i;
      result.chainRootHash = expectedPrev;
      return result;
    }

    if (entry.prevHash.toLowerCase() !== expectedPrev) {
      result.firstTamperedSeq = i;
      result.chainRootHash = expectedPrev;
      return result;
    }

    const computed = await computeEntryHash(
      entry.seq,
      entry.tick,
      entry.actorId ?? '',
      entry.eventType ?? '',
      entry.payload ?? '',
      expectedPrev
    );

    if (entry.hash.toLowerCase() !== computed) {
      result.firstTamperedSeq = i;
      result.chainRootHash = expectedPrev;
      return result;
    }

    expectedPrev = computed;
    result.verifiedEntries = i + 1;
  }

  result.isValid = true;
  result.chainRootHash = expectedPrev;
  return result;
}

export async function runTamperProbe(genesisHash, entries, targetSeq, tamperedPayload) {
  if (!Array.isArray(entries) || targetSeq < 0 || targetSeq >= entries.length) {
    return verifyChain(genesisHash, entries);
  }
  const probe = entries.map((src, i) => (i === targetSeq ? { ...src, payload: tamperedPayload } : src));
  return verifyChain(genesisHash, probe);
}
