import { test } from "node:test";
import assert from "node:assert/strict";
import { formatPrice } from "./utils.ts";

// Isti rezultat na serveru (Node) i u pregledniku: Chrome nema podatke za `bs-BA` pa bi Intl
// dao "15.00", a server "15,00" — i hidratacija bi pala (React #418).
test("cijena: decimalni zarez, dvije decimale, tačka za hiljade", () => {
  assert.equal(formatPrice(15), "15,00 KM");
  assert.equal(formatPrice(9.5), "9,50 KM");
  assert.equal(formatPrice(0), "0,00 KM");
  assert.equal(formatPrice(1234.5), "1.234,50 KM");
  assert.equal(formatPrice(1234567.891), "1.234.567,89 KM");
  assert.equal(formatPrice(-12.3), "-12,30 KM");
});
