import { useEffect, useRef, useState } from "react";
import { Input } from "antd";
import { searchPlaces } from "../services/place-search.api";
import { parseCoordinates, type Place } from "../utils/place-search";

interface Props {
  /** What the map shows now: west, south, east, north. */
  viewbox: () => string;
  onFound: (place: Place) => void;
}

/** Finds a street, barangay, landmark or pasted coordinates, and moves the map there. */
export function PlaceSearch({ viewbox, onFound }: Props) {
  const [places, setPlaces] = useState<Place[]>([]);
  const [problem, setProblem] = useState<string | null>(null);
  const [searching, setSearching] = useState(false);
  const running = useRef<AbortController | null>(null);
  useEffect(() => () => running.current?.abort(), []);

  const clear = () => { running.current?.abort(); setPlaces([]); setProblem(null); setSearching(false); };

  const search = async (typed: string) => {
    clear();
    const text = typed.trim();
    if (!text) return;
    const at = parseCoordinates(text);
    if (at) { onFound({ id: text, name: text, at, bounds: null }); return; }

    const mine = new AbortController();
    running.current = mine;
    setSearching(true);
    try {
      const found = await searchPlaces(text, viewbox(), mine.signal);
      if (mine.signal.aborted) return;
      setPlaces(found);
      if (found.length === 0) setProblem("Nothing found. Try the street, barangay or a landmark with the city, without the house number.");
    } catch {
      if (!mine.signal.aborted) setProblem("The search can't be reached now. You can still zoom in and click the map.");
    } finally {
      if (!mine.signal.aborted) setSearching(false);
    }
  };

  return (
    <div className="mb-3">
      <Input.Search allowClear enterButton="Search" aria-label="Search for a place" placeholder="Street, barangay or landmark, or latitude, longitude" maxLength={200}
        loading={searching} onSearch={(text) => void search(text)} />
      <div role="status">{problem && <div className="mt-1 text-sm text-gray-500">{problem}</div>}</div>
      {places.length > 0 && (
        <ul className="m-0 mt-1 max-h-40 list-none overflow-y-auto rounded-lg border border-solid border-gray-200 p-0 dark:border-gray-700">
          {places.map((p) => (
            <li key={p.id}>
              <button type="button" className="w-full cursor-pointer border-0 bg-transparent px-3 py-2 text-left text-inherit hover:bg-gray-500/10"
                onClick={() => { setPlaces([]); onFound(p); }}>{p.name}</button>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
