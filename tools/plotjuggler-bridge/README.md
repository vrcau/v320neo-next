# PlotJuggler 4 Bridge for AvionicsBus

Zero-dependency Node.js tools to feed AvionicsBus data into **PlotJuggler 4** (and Foxglove Studio / Lichtblick).

Requires Node.js 20+ (no `npm install` needed).

## 1. Real-Time Streaming (Foxglove Bridge)

1. In Unity Editor, open **`Tools -> V320NeoNext -> Avionics Bus HTTP Bridge`**, click **Start**, and enter **Play Mode**.
2. Start the bridge:
   ```bash
   node tools/plotjuggler-bridge/foxglove-bridge.mjs
   ```
   Optional flags:
   - `--http-url http://127.0.0.1:18230` (Unity HTTP Bridge URL)
   - `--ws-port 8765` (Foxglove WebSocket listening port)
   - `--rate 20` (SSE batch fetch rate in Hz)
   - `--bus <busId>` (target AvionicsBus ID when multiple aircraft exist)
3. In **PlotJuggler 4**:
   - Open **Sources -> Streaming -> Foxglove Bridge**.
   - Connect to `ws://127.0.0.1:8765`.
   - Select the `/avionics/*` topics you want (e.g. `/avionics/FlyByWireDebug`, `/avionics/ADIRS`) and start plotting.

## 2. Offline Recordings (`AvionicsBusRecorder` JSON -> CSV)

Convert an exported `AvionicsBusRecorder` JSON file into a PlotJuggler-compatible CSV:

```bash
node tools/plotjuggler-bridge/recorder-to-csv.mjs path/to/recording.json
```

This writes `path/to/recording.csv` with `time` as the first column (`Vector3` split into `.x/.y/.z`, `Bool` mapped to `1`/`0`). Open the CSV directly in **PlotJuggler 4** via **Sources -> File**.
