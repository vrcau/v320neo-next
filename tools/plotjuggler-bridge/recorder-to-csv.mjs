#!/usr/bin/env node
/**
 * Converts AvionicsBusRecorder exported JSON files into PlotJuggler-compatible CSV files.
 *
 * Usage:
 *   node tools/plotjuggler-bridge/recorder-to-csv.mjs <input.json> [-o output.csv] [--include-strings]
 */

import fs from "node:fs";
import path from "node:path";

function parseArgs(argv) {
  const args = {
    input: null,
    output: null,
    includeStrings: false,
  };

  for (let i = 2; i < argv.length; i++) {
    const a = argv[i];
    if ((a === "-o" || a === "--output") && argv[i + 1]) args.output = argv[++i];
    else if (a === "--include-strings") args.includeStrings = true;
    else if (a === "-h" || a === "--help") {
      console.log("Usage: node recorder-to-csv.mjs <input.json> [-o output.csv] [--include-strings]");
      process.exit(0);
    } else if (!args.input) {
      args.input = a;
    }
  }

  if (!args.input) {
    console.error("Error: missing input JSON file path.");
    console.error("Usage: node recorder-to-csv.mjs <input.json> [-o output.csv] [--include-strings]");
    process.exit(1);
  }

  if (!args.output) {
    const parsed = path.parse(args.input);
    args.output = path.join(parsed.dir, `${parsed.name}.csv`);
  }

  return args;
}

function escapeCsvCell(value) {
  if (value === null || value === undefined) return "";
  const str = String(value);
  if (str.includes(",") || str.includes('"') || str.includes("\n") || str.includes("\r")) {
    return `"${str.replace(/"/g, '""')}"`;
  }
  return str;
}

function main() {
  const args = parseArgs(process.argv);
  const raw = fs.readFileSync(args.input, "utf8");
  const data = JSON.parse(raw);

  const times = Array.isArray(data.times) ? data.times : [];
  const parameters = Array.isArray(data.parameters) ? data.parameters : [];

  if (times.length === 0 || parameters.length === 0) {
    console.error("Error: JSON does not contain valid 'times' and 'parameters' arrays.");
    process.exit(1);
  }

  const columns = [];
  for (const p of parameters) {
    const baseName = p.name && p.name.length > 0 ? p.name : p.key;
    const values = Array.isArray(p.values) ? p.values : [];

    if (p.type === "String" && !args.includeStrings) {
      continue;
    }

    if (p.type === "Vector3") {
      columns.push({ header: `${baseName}.x`, extract: (i) => (Array.isArray(values[i]) ? values[i][0] : "") });
      columns.push({ header: `${baseName}.y`, extract: (i) => (Array.isArray(values[i]) ? values[i][1] : "") });
      columns.push({ header: `${baseName}.z`, extract: (i) => (Array.isArray(values[i]) ? values[i][2] : "") });
    } else if (p.type === "Bool") {
      columns.push({
        header: baseName,
        extract: (i) => (values[i] === true ? 1 : values[i] === false ? 0 : ""),
      });
    } else {
      columns.push({
        header: baseName,
        extract: (i) => (values[i] === null || values[i] === undefined ? "" : values[i]),
      });
    }
  }

  const lines = new Array(times.length + 1);
  lines[0] = ["time", ...columns.map((c) => escapeCsvCell(c.header))].join(",");

  for (let i = 0; i < times.length; i++) {
    const row = new Array(columns.length + 1);
    row[0] = times[i] === null || times[i] === undefined ? "" : String(times[i]);
    for (let c = 0; c < columns.length; c++) {
      row[c + 1] = escapeCsvCell(columns[c].extract(i));
    }
    lines[i + 1] = row.join(",");
  }

  fs.writeFileSync(args.output, lines.join("\n") + "\n", "utf8");
  console.log(`Exported ${times.length} rows, ${columns.length} columns -> ${args.output}`);
}

main();
