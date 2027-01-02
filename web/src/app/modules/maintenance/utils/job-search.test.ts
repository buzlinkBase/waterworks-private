import { describe, expect, it } from "vitest";
import { readJobSearch, toJobQuery, writeJobSearch } from "./job-search";

describe("the address of the job orders page", () => {
  it("shows the open jobs as a list unless it says otherwise", () => {
    expect(readJobSearch({})).toEqual({ view: "list", status: "Open" });
    expect(writeJobSearch(readJobSearch({}))).toEqual({});
  });

  it("keeps what it knows, as text, and drops the rest", () => {
    const search = readJobSearch({ view: "board", search: 123, late: "true", unassigned: false, crewId: "", other: "x" });
    expect(search).toEqual({ view: "board", status: "Open", search: "123", late: true });
    expect(readJobSearch(writeJobSearch(search))).toEqual(search);
  });

  it("asks for every status with All, and for all unfinished jobs on the board and the map", () => {
    expect(toJobQuery(readJobSearch({ status: "All" }), 3)).toMatchObject({ status: undefined, page: 3, pageSize: 25 });
    expect(toJobQuery(readJobSearch({ status: "Closed", view: "map" }), 3)).toMatchObject({ status: "Open", page: 1, pageSize: 200 });
  });
});
