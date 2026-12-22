import { readFileSync } from "node:fs";

const worker = readFileSync("web/worker.js", "utf8");
const html = readFileSync("web/index.html", "utf8");
const boundary = worker.indexOf("\nconst time=");
if (!worker.startsWith("const PAGE=") || boundary < 0) {
  throw new Error("Worker PAGE declaration was not found.");
}
const declaration = worker.slice(0, boundary).trimEnd();
const encoded = declaration.slice("const PAGE=".length).replace(/;$/, "");
let embedded;
try {
  embedded = JSON.parse(encoded);
} catch (error) {
  throw new Error("Worker PAGE declaration is not valid JSON: " + error.message);
}
const normalizeLineEndings = (value) => value.replace(/\\r\\n/g, "\\n");
if (normalizeLineEndings(embedded) !== normalizeLineEndings(html)) {
  throw new Error("web/index.html and the PAGE embedded in web/worker.js are out of sync.");
}
process.stdout.write("Web panel source and Worker PAGE are synchronized.\n");
