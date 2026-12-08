#!/usr/bin/env node
/**
 * Zero-dependency Foxglove WebSocket Bridge (foxglove.websocket.v1) for AvionicsBus HTTP Bridge.
 * Subscribes to Unity Editor's SSE batch stream and exposes grouped JSON topics to PlotJuggler 4 / Foxglove Studio.
 *
 * Usage:
 *   node tools/plotjuggler-bridge/foxglove-bridge.mjs [--http-url http://127.0.0.1:18230] [--ws-port 8765] [--rate 20] [--bus <busId>]
 */

import http from "node:http";
import crypto from "node:crypto";

const WS_GUID = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";
const FOXGLOVE_SUBPROTOCOL = "foxglove.websocket.v1";
const OPCODE_MESSAGE_DATA = 1;

function parseArgs(argv) {
  const args = {
    httpUrl: "http://127.0.0.1:18230",
    wsPort: 8765,
    rate: 20,
    bus: null,
  };

  for (let i = 2; i < argv.length; i++) {
    const a = argv[i];
    if (a === "--http-url" && argv[i + 1]) args.httpUrl = argv[++i].replace(/\/+$/, "");
    else if (a === "--ws-port" && argv[i + 1]) args.wsPort = Number(argv[++i]);
    else if (a === "--rate" && argv[i + 1]) args.rate = Number(argv[++i]);
    else if (a === "--bus" && argv[i + 1]) args.bus = argv[++i];
    else if (a === "-h" || a === "--help") {
      console.log(
        "Usage: node foxglove-bridge.mjs [--http-url http://127.0.0.1:18230] [--ws-port 8765] [--rate 20] [--bus <busId>]"
      );
      process.exit(0);
    }
  }
  return args;
}

function httpGetJson(url, timeoutMs = 3000) {
  return new Promise((resolve, reject) => {
    const req = http.get(url, (res) => {
      let body = "";
      res.setEncoding("utf8");
      res.on("data", (chunk) => {
        body += chunk;
      });
      res.on("end", () => {
        if (res.statusCode < 200 || res.statusCode >= 300) {
          reject(new Error(`HTTP ${res.statusCode}`));
          return;
        }
        try {
          resolve(JSON.parse(body));
        } catch (err) {
          reject(err);
        }
      });
    });

    req.setTimeout(timeoutMs, () => {
      req.destroy(new Error("Request timeout"));
    });
    req.on("error", reject);
  });
}

function sanitizeSegment(text) {
  return String(text || "bus").replace(/[^A-Za-z0-9_.-]+/g, "_");
}

function classifyParameter(param) {
  const name = param.name || param.key;
  const m = name.match(/^[A-Za-z0-9]+_(?:Frequent|Infrequent|Frqeuent)_([^_]+)_(.+)$/i);
  if (m) {
    return { system: m[1], field: m[2] };
  }
  const m2 = name.match(/^([^_]+)_(?:Frequent|Infrequent)_(.+)$/i);
  if (m2) {
    return { system: m2[1], field: m2[2] };
  }
  return { system: "General", field: name };
}

function jsonSchemaPropertyFor(type) {
  switch (type) {
    case "Float":
      return { type: "number" };
    case "Int":
    case "Byte":
      return { type: "integer" };
    case "Bool":
      return { type: "boolean" };
    case "String":
      return { type: "string" };
    case "Vector3":
      return {
        type: "object",
        properties: {
          x: { type: "number" },
          y: { type: "number" },
          z: { type: "number" },
        },
      };
    default:
      return {};
  }
}

function buildChannelsForBuses(buses, parameters) {
  const systemMap = new Map();

  for (const p of parameters) {
    const { system, field } = classifyParameter(p);
    if (!systemMap.has(system)) systemMap.set(system, []);
    systemMap.get(system).push({ ...p, field });
  }

  const sortedSystems = [...systemMap.keys()].sort();
  const multiBus = buses.length > 1;
  const channels = [];
  let nextId = 1;

  for (const bus of buses) {
    const busPrefix = multiBus
      ? `/${sanitizeSegment(bus.name)}_${bus.busId}`
      : "/avionics";

    for (const system of sortedSystems) {
      const rawParams = systemMap.get(system);
      const properties = {};
      const usedFields = new Set();
      const params = [];

      for (const p of rawParams) {
        let field = p.field;
        if (usedFields.has(field)) field = `${field}_${p.id}`;
        usedFields.add(field);
        params.push({ ...p, field });
        properties[field] = jsonSchemaPropertyFor(p.type);
      }

      const schemaObj = {
        type: "object",
        properties,
      };

      channels.push({
        id: nextId++,
        busId: bus.busId,
        topic: `${busPrefix}/${system}`,
        encoding: "json",
        schemaName: `avionics.${system}`,
        schemaEncoding: "jsonschema",
        schema: JSON.stringify(schemaObj),
        params,
      });
    }
  }

  return channels;
}

/**
 * Converts Unity simulation time (seconds, which resets to 0 on each Play Mode enter)
 * into strictly monotonic UNIX-epoch nanoseconds while preserving exact FixedUpdate dt.
 */
class MonotonicTimestampMapper {
  constructor() {
    this.anchorEpochNs = null;
    this.anchorSimSec = 0;
    this.lastSimSec = -1;
    this.lastOutNs = 0n;
  }

  map(simSec) {
    const nowEpochNs = BigInt(Date.now()) * 1_000_000n;
    const validSim = typeof simSec === "number" && Number.isFinite(simSec) ? simSec : 0;

    if (this.anchorEpochNs === null || validSim < this.lastSimSec - 1e-6) {
      const minAnchor = this.lastOutNs + 1_000_000n;
      this.anchorEpochNs = nowEpochNs > minAnchor ? nowEpochNs : minAnchor;
      this.anchorSimSec = validSim;
    }

    const deltaNs = BigInt(Math.max(0, Math.round((validSim - this.anchorSimSec) * 1e9)));
    let outNs = this.anchorEpochNs + deltaNs;
    if (outNs <= this.lastOutNs) {
      outNs = this.lastOutNs + 1n;
    }

    this.lastSimSec = validSim;
    this.lastOutNs = outNs;
    return outNs;
  }
}

// --- Minimal RFC 6455 WebSocket Frame Helpers ---

function encodeWsFrame(opcode, payloadBuffer) {
  const len = payloadBuffer.length;
  let header;

  if (len < 126) {
    header = Buffer.allocUnsafe(2);
    header[0] = 0x80 | opcode;
    header[1] = len;
  } else if (len < 65536) {
    header = Buffer.allocUnsafe(4);
    header[0] = 0x80 | opcode;
    header[1] = 126;
    header.writeUInt16BE(len, 2);
  } else {
    header = Buffer.allocUnsafe(10);
    header[0] = 0x80 | opcode;
    header[1] = 127;
    header.writeBigUInt64BE(BigInt(len), 2);
  }

  return Buffer.concat([header, payloadBuffer]);
}

class WsClient {
  constructor(socket, onMessage, onClose) {
    this.socket = socket;
    this.onMessage = onMessage;
    this.onClose = onClose;
    this.closed = false;
    this.rxBuffer = Buffer.alloc(0);
    this.fragOpcode = 0;
    this.fragChunks = [];
    this.subscriptionsByChannel = new Map();
    this.channelBySubscription = new Map();

    socket.on("data", (chunk) => this._onData(chunk));
    socket.on("close", () => this._handleClose());
    socket.on("error", () => this._handleClose());
  }

  sendJson(obj) {
    if (this.closed) return;
    const payload = Buffer.from(JSON.stringify(obj), "utf8");
    this._safeWrite(encodeWsFrame(0x1, payload));
  }

  sendBinary(buf) {
    if (this.closed) return;
    this._safeWrite(encodeWsFrame(0x2, buf));
  }

  close() {
    if (this.closed) return;
    this._safeWrite(encodeWsFrame(0x8, Buffer.alloc(0)));
    this.socket.destroy();
    this._handleClose();
  }

  _safeWrite(buf) {
    if (this.closed || this.socket.destroyed) return;
    try {
      this.socket.write(buf);
    } catch {
      this._handleClose();
    }
  }

  _handleClose() {
    if (this.closed) return;
    this.closed = true;
    this.onClose(this);
  }

  _onData(chunk) {
    this.rxBuffer = Buffer.concat([this.rxBuffer, chunk]);

    while (this.rxBuffer.length >= 2) {
      const b0 = this.rxBuffer[0];
      const b1 = this.rxBuffer[1];
      const fin = (b0 & 0x80) !== 0;
      const opcode = b0 & 0x0f;
      const masked = (b1 & 0x80) !== 0;
      let payloadLen = b1 & 0x7f;
      let offset = 2;

      if (payloadLen === 126) {
        if (this.rxBuffer.length < 4) return;
        payloadLen = this.rxBuffer.readUInt16BE(2);
        offset = 4;
      } else if (payloadLen === 127) {
        if (this.rxBuffer.length < 10) return;
        payloadLen = Number(this.rxBuffer.readBigUInt64BE(2));
        offset = 10;
      }

      const maskLen = masked ? 4 : 0;
      const totalLen = offset + maskLen + payloadLen;
      if (this.rxBuffer.length < totalLen) return;

      let payload = this.rxBuffer.subarray(offset + maskLen, totalLen);
      if (masked) {
        const mask = this.rxBuffer.subarray(offset, offset + 4);
        const unmasked = Buffer.allocUnsafe(payloadLen);
        for (let i = 0; i < payloadLen; i++) {
          unmasked[i] = payload[i] ^ mask[i & 3];
        }
        payload = unmasked;
      }

      this.rxBuffer = this.rxBuffer.subarray(totalLen);

      if (opcode === 0x8) {
        this.close();
        return;
      }
      if (opcode === 0x9) {
        this._safeWrite(encodeWsFrame(0xa, payload));
        continue;
      }
      if (opcode === 0xa) {
        continue;
      }

      if (opcode !== 0x0) {
        this.fragOpcode = opcode;
        this.fragChunks = [payload];
      } else {
        this.fragChunks.push(payload);
      }

      if (fin) {
        const full = Buffer.concat(this.fragChunks);
        const finalOpcode = this.fragOpcode;
        this.fragChunks = [];
        this.fragOpcode = 0;
        if (finalOpcode === 0x1) {
          this.onMessage(this, full.toString("utf8"));
        }
      }
    }
  }
}

function packFoxgloveMessageData(subscriptionId, timestampNs, jsonBytes) {
  const frame = Buffer.allocUnsafe(13 + jsonBytes.length);
  frame.writeUInt8(OPCODE_MESSAGE_DATA, 0);
  frame.writeUInt32LE(subscriptionId >>> 0, 1);
  frame.writeBigUInt64LE(timestampNs, 5);
  jsonBytes.copy(frame, 13);
  return frame;
}

class SseSubscription {
  constructor(url, busId, onBatch) {
    this.url = url;
    this.busId = busId;
    this.onBatch = onBatch;
    this.stopped = false;
    this.req = null;
    this.retryTimer = null;
    this._connect();
  }

  stop() {
    this.stopped = true;
    if (this.retryTimer) {
      clearTimeout(this.retryTimer);
      this.retryTimer = null;
    }
    if (this.req) {
      this.req.destroy();
      this.req = null;
    }
  }

  _scheduleRetry(reason) {
    if (this.stopped) return;
    console.log(`[Bridge] SSE for bus ${this.busId} disconnected (${reason}); retrying in 1s...`);
    this.retryTimer = setTimeout(() => {
      this.retryTimer = null;
      if (!this.stopped) this._connect();
    }, 1000);
  }

  _connect() {
    if (this.stopped) return;

    const req = http.get(this.url, (res) => {
      if (this.stopped) {
        res.destroy();
        return;
      }
      if (res.statusCode !== 200) {
        res.resume();
        this._scheduleRetry(`HTTP ${res.statusCode}`);
        return;
      }

      res.setEncoding("utf8");
      let buffer = "";
      let eventName = "";
      let dataLines = [];

      res.on("data", (chunk) => {
        if (this.stopped) return;
        buffer += chunk;

        let nl;
        while ((nl = buffer.indexOf("\n")) !== -1) {
          const line = buffer.slice(0, nl).replace(/\r$/, "");
          buffer = buffer.slice(nl + 1);

          if (line === "") {
            if (eventName === "batch" && dataLines.length > 0) {
              try {
                this.onBatch(this.busId, JSON.parse(dataLines.join("\n")));
              } catch {
                // Ignore malformed frames
              }
            }
            eventName = "";
            dataLines = [];
          } else if (line.startsWith("event:")) {
            eventName = line.slice(6).trim();
          } else if (line.startsWith("data:")) {
            dataLines.push(line.slice(5).trimStart());
          }
        }
      });

      res.on("end", () => {
        this._scheduleRetry("stream ended");
      });

      res.on("error", (err) => {
        this._scheduleRetry(err.message);
      });
    });

    req.on("error", (err) => {
      if (!this.stopped) this._scheduleRetry(err.message);
    });

    this.req = req;
  }
}

async function fetchInitialMetadata(httpUrl, requestedBus, isStopping) {
  while (!isStopping()) {
    try {
      const [schemaData, busesData] = await Promise.all([
        httpGetJson(`${httpUrl}/api/v1/schema`),
        httpGetJson(`${httpUrl}/api/v1/buses`),
      ]);
      const parameters = Array.isArray(schemaData.parameters) ? schemaData.parameters : [];
      let buses = Array.isArray(busesData.buses) ? busesData.buses : [];

      if (buses.length === 0) {
        throw new Error("No AvionicsBus detected yet in Unity scene");
      }

      if (requestedBus !== null) {
        const numeric = Number(requestedBus);
        const matched = buses.filter((b, idx) => b.busId === numeric || idx === numeric || b.name === requestedBus);
        if (matched.length === 0) {
          console.log("[Bridge] Available buses:");
          buses.forEach((b, idx) => console.log(`  [${idx}] busId=${b.busId} name=${b.name} ready=${b.ready} path=${b.path}`));
          throw new Error(`Requested --bus '${requestedBus}' not found`);
        }
        buses = matched;
      }

      return { parameters, buses };
    } catch (err) {
      if (isStopping()) process.exit(0);
      console.log(`[Bridge] Waiting for Unity HTTP Bridge at ${httpUrl} (${err.message})...`);
      await new Promise((r) => setTimeout(r, 2000));
    }
  }
  process.exit(0);
}

async function main() {
  const config = parseArgs(process.argv);
  const clients = new Set();
  const activeSseByBus = new Map(); // busId -> { sub: SseSubscription, keysKey }
  let server = null;
  let syncTimer = null;
  let stopping = false;

  function shutdown() {
    if (stopping) process.exit(0);
    stopping = true;
    console.log("\n[Bridge] Shutting down...");
    if (syncTimer) clearTimeout(syncTimer);
    for (const entry of activeSseByBus.values()) {
      entry.sub.stop();
    }
    activeSseByBus.clear();
    for (const client of [...clients]) {
      client.close();
    }
    clients.clear();
    if (server) {
      try { server.close(); } catch { }
    }
    if (process.stdin.isTTY) {
      try { process.stdin.setRawMode(false); } catch { }
      process.stdin.pause();
    }
    process.exit(0);
  }

  process.on("SIGINT", shutdown);
  process.on("SIGBREAK", shutdown);
  process.on("SIGTERM", shutdown);

  // Fallback for Windows terminals where SIGINT may be delivered as raw 0x03 on stdin
  if (process.stdin.isTTY) {
    try {
      process.stdin.setRawMode(true);
      process.stdin.resume();
      process.stdin.on("data", (buf) => {
        if (buf.includes(0x03) || buf.toString("utf8").toLowerCase() === "q") {
          shutdown();
        }
      });
    } catch {
      // Ignore if terminal does not support raw mode
    }
  }

  console.log(`[Bridge] Connecting to Unity HTTP Bridge: ${config.httpUrl}`);

  const { parameters, buses } = await fetchInitialMetadata(config.httpUrl, config.bus, () => stopping);
  console.log(`[Bridge] Detected ${buses.length} AvionicsBus instance(s):`);
  buses.forEach((b, idx) => {
    console.log(`  [${idx}] busId=${b.busId}  name=${b.name}  ready=${b.ready}  path=${b.path}`);
  });

  const channels = buildChannelsForBuses(buses, parameters);
  const channelById = new Map(channels.map((c) => [c.id, c]));
  const advertiseChannels = channels.map(({ id, topic, encoding, schemaName, schemaEncoding, schema }) => ({
    id,
    topic,
    encoding,
    schemaName,
    schemaEncoding,
    schema,
  }));

  console.log(`[Bridge] Advertising ${channels.length} topics (${parameters.length} parameters per bus).`);

  const sessionId = crypto.randomUUID();
  const timestampMapperByBus = new Map();

  let pushedFramesSinceLog = 0;
  let lastStatLogTime = Date.now();
  let loggedFirstPayload = false;

  function getTimestampMapper(busId) {
    if (!timestampMapperByBus.has(busId)) {
      timestampMapperByBus.set(busId, new MonotonicTimestampMapper());
    }
    return timestampMapperByBus.get(busId);
  }

  function getSubscribedChannelsByBus() {
    const byBus = new Map();
    for (const client of clients) {
      for (const chId of client.subscriptionsByChannel.keys()) {
        const ch = channelById.get(chId);
        if (!ch) continue;
        if (!byBus.has(ch.busId)) byBus.set(ch.busId, new Set());
        byBus.get(ch.busId).add(chId);
      }
    }
    return byBus;
  }

  function scheduleSyncSseSubscriptions() {
    if (syncTimer) clearTimeout(syncTimer);
    syncTimer = setTimeout(() => {
      syncTimer = null;
      syncSseSubscriptions();
    }, 80);
  }

  function syncSseSubscriptions() {
    if (stopping) return;
    const byBus = getSubscribedChannelsByBus();

    for (const [busId, entry] of activeSseByBus.entries()) {
      if (!byBus.has(busId)) {
        entry.sub.stop();
        activeSseByBus.delete(busId);
        console.log(`[Bridge] Stopped SSE stream for bus ${busId} (no subscribers).`);
      }
    }

    for (const [busId, chIds] of byBus.entries()) {
      const keys = [];
      for (const chId of [...chIds].sort((a, b) => a - b)) {
        const ch = channelById.get(chId);
        if (!ch) continue;
        for (const p of ch.params) keys.push(p.key);
      }

      const nextKeysKey = keys.join(",");
      const existing = activeSseByBus.get(busId);
      if (existing && existing.keysKey === nextKeysKey) continue;

      if (existing) existing.sub.stop();

      const params = new URLSearchParams({
        bus: String(busId),
        mode: "batch",
        rate: String(config.rate),
        keys: nextKeysKey,
      });
      const url = `${config.httpUrl}/api/v1/stream?${params.toString()}`;
      console.log(`[Bridge] Opening SSE stream for bus ${busId} (${keys.length} params, ${config.rate} Hz)...`);
      const sub = new SseSubscription(url, busId, dispatchBatch);
      activeSseByBus.set(busId, { sub, keysKey: nextKeysKey });
    }
  }

  function dispatchBatch(busId, batch) {
    const count = batch.count || 0;
    const times = batch.times || [];
    const values = batch.values || {};
    if (count === 0) return;

    const byBus = getSubscribedChannelsByBus();
    const activeChannels = byBus.get(busId);
    if (!activeChannels || activeChannels.size === 0) return;

    const mapper = getTimestampMapper(busId);
    const frameTimestamps = new Array(count);
    for (let i = 0; i < count; i++) {
      frameTimestamps[i] = mapper.map(times[i]);
    }

    for (const chId of activeChannels) {
      const ch = channelById.get(chId);
      if (!ch) continue;

      for (let i = 0; i < count; i++) {
        const tsNs = frameTimestamps[i];
        const obj = {};

        for (const p of ch.params) {
          const col = values[p.key];
          if (!col || i >= col.length) continue;
          const v = col[i];
          if (v === null || v === undefined) continue;

          if (p.type === "Vector3" && Array.isArray(v) && v.length === 3) {
            obj[p.field] = { x: v[0] ?? 0, y: v[1] ?? 0, z: v[2] ?? 0 };
          } else {
            obj[p.field] = v;
          }
        }

        const jsonStr = JSON.stringify(obj);
        const jsonBytes = Buffer.from(jsonStr, "utf8");

        if (!loggedFirstPayload) {
          loggedFirstPayload = true;
          console.log(`[Bridge] First sample pushed on ${ch.topic} (tsNs=${tsNs}): ${jsonStr.slice(0, 180)}`);
        }

        for (const client of clients) {
          const subIds = client.subscriptionsByChannel.get(chId);
          if (!subIds || subIds.size === 0) continue;
          for (const subId of subIds) {
            client.sendBinary(packFoxgloveMessageData(subId, tsNs, jsonBytes));
          }
        }
      }
    }

    pushedFramesSinceLog += count;
    const now = Date.now();
    if (now - lastStatLogTime >= 3000) {
      console.log(
        `[Bridge] Streamed ${pushedFramesSinceLog} frame(s) from bus ${busId} (sim t=${times[count - 1]?.toFixed(2)}s, clients=${clients.size})`
      );
      pushedFramesSinceLog = 0;
      lastStatLogTime = now;
    }
  }

  function handleClientMessage(client, text) {
    let msg;
    try {
      msg = JSON.parse(text);
    } catch {
      return;
    }

    if (msg.op === "subscribe" && Array.isArray(msg.subscriptions)) {
      const subscribedTopics = [];
      for (const sub of msg.subscriptions) {
        const subId = Number(sub.id);
        const chId = Number(sub.channelId);
        const ch = channelById.get(chId);
        if (!ch) continue;

        if (!client.subscriptionsByChannel.has(chId)) {
          client.subscriptionsByChannel.set(chId, new Set());
        }
        client.subscriptionsByChannel.get(chId).add(subId);
        client.channelBySubscription.set(subId, chId);
        subscribedTopics.push(ch.topic);
      }
      if (subscribedTopics.length > 0) {
        console.log(`[Bridge] Client subscribed to: ${subscribedTopics.join(", ")}`);
      }
      scheduleSyncSseSubscriptions();
    } else if (msg.op === "unsubscribe" && Array.isArray(msg.subscriptionIds)) {
      for (const rawId of msg.subscriptionIds) {
        const subId = Number(rawId);
        const chId = client.channelBySubscription.get(subId);
        if (chId === undefined) continue;
        client.channelBySubscription.delete(subId);
        const set = client.subscriptionsByChannel.get(chId);
        if (set) {
          set.delete(subId);
          if (set.size === 0) client.subscriptionsByChannel.delete(chId);
        }
      }
      scheduleSyncSseSubscriptions();
    }
  }

  server = http.createServer((req, res) => {
    res.writeHead(200, { "Content-Type": "text/plain; charset=utf-8" });
    res.end(`AvionicsBus Foxglove Bridge is running. Connect via ws://127.0.0.1:${config.wsPort}\n`);
  });

  server.on("upgrade", (req, socket) => {
    const key = req.headers["sec-websocket-key"];
    if (!key) {
      socket.destroy();
      return;
    }

    const accept = crypto.createHash("sha1").update(key + WS_GUID).digest("base64");
    const reqProtocols = String(req.headers["sec-websocket-protocol"] || "")
      .split(",")
      .map((s) => s.trim())
      .filter(Boolean);

    const headers = [
      "HTTP/1.1 101 Switching Protocols",
      "Upgrade: websocket",
      "Connection: Upgrade",
      `Sec-WebSocket-Accept: ${accept}`,
    ];
    if (reqProtocols.includes(FOXGLOVE_SUBPROTOCOL)) {
      headers.push(`Sec-WebSocket-Protocol: ${FOXGLOVE_SUBPROTOCOL}`);
    }
    headers.push("", "");
    socket.write(headers.join("\r\n"));

    const client = new WsClient(
      socket,
      handleClientMessage,
      (closedClient) => {
        clients.delete(closedClient);
        console.log(`[Bridge] Client disconnected (active: ${clients.size})`);
        scheduleSyncSseSubscriptions();
      }
    );

    clients.add(client);
    console.log(`[Bridge] Client connected (active: ${clients.size})`);

    client.sendJson({
      op: "serverInfo",
      name: "AvionicsBus Foxglove Bridge",
      capabilities: [],
      supportedEncodings: ["json"],
      metadata: { source: config.httpUrl },
      sessionId,
    });
    client.sendJson({
      op: "advertise",
      channels: advertiseChannels,
    });
  });

  server.listen(config.wsPort, "127.0.0.1", () => {
    console.log(`[Bridge] Foxglove Bridge listening on ws://127.0.0.1:${config.wsPort}`);
    console.log(`[Bridge] Press Ctrl+C or 'q' to stop.`);
  });
}

main().catch((err) => {
  console.error("[Bridge] Fatal error:", err);
  process.exit(1);
});
