import { act } from "react";
import { createRoot, type Root } from "react-dom/client";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { PlaceSearch } from "./place-search";

let root: Root;
let page: HTMLElement;
const show = (onFound: () => void) => act(async () => root.render(<PlaceSearch viewbox={() => "1,2,3,4"} onFound={onFound} />));
const write = (text: string) => act(async () => {
  const box = page.querySelector("input")!;
  Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, "value")!.set!.call(box, text);
  box.dispatchEvent(new Event("input", { bubbles: true }));
});

const type = async (text: string) => {
  await write(text);
  await act(async () => [...page.querySelectorAll("button")].find((b) => b.textContent === "Search")!.click());
};
const answer = (body: unknown, ok = true) => vi.fn().mockResolvedValue({ ok, status: ok ? 200 : 503, json: async () => body });

describe("PlaceSearch", () => {
  beforeEach(() => {
    vi.stubGlobal("IS_REACT_ACT_ENVIRONMENT", true);
    page = document.body.appendChild(document.createElement("div"));
    root = createRoot(page);
  });
  afterEach(async () => {
    await act(async () => root.unmount());
    page.remove();
    vi.unstubAllGlobals();
  });

  it("searches only when asked, and hands over the chosen place", async () => {
    const fetch = answer([{ place_id: 1, display_name: "Fuente Osmeña, Cebu City", lat: "10.31", lon: "123.89" }]);
    vi.stubGlobal("fetch", fetch);
    const onFound = vi.fn();
    await show(onFound);
    await write("Fuente");
    expect(fetch).not.toHaveBeenCalled();

    await type("Fuente Osmeña");
    await act(async () => page.querySelector<HTMLButtonElement>("li button")!.click());
    expect(fetch).toHaveBeenCalledTimes(1);
    expect(onFound).toHaveBeenCalledWith(expect.objectContaining({ at: [10.31, 123.89] }));
  });

  it("goes straight to typed coordinates, and says when nothing is found or the search is down", async () => {
    const fetch = answer([]);
    vi.stubGlobal("fetch", fetch);
    const onFound = vi.fn();
    await show(onFound);
    await type("10.3157, 123.8854");
    expect(onFound).toHaveBeenCalledWith(expect.objectContaining({ at: [10.3157, 123.8854] }));
    expect(fetch).not.toHaveBeenCalled();

    await type("nowhere at all");
    expect(page.textContent).toContain("Nothing found");
    vi.stubGlobal("fetch", answer(null, false));
    await type("Cebu");
    expect(page.textContent).toContain("can't be reached");
  });
});
