/** One line of the consumers file, every cell as text (the API reads numbers and dates itself). */
export interface ConsumerImportRow {
  row: number;
  accountNo: string | null; name: string | null; address: string | null; contactNo: string | null; email: string | null; careOf: string | null;
  classification: string | null; barangay: string | null; zone: string | null; route: string | null; sequence: string | null; state: string | null;
  latitude: string | null; longitude: string | null;
  meterNo: string | null; meterBrand: string | null; meterSize: string | null; initialReading: string | null; meterInstalledDate: string | null;
  openingBalance: string | null; balanceDate: string | null;
}

export type ImportField = Exclude<keyof ConsumerImportRow, "row">;

export interface ConsumerImportRequest {
  key: string;
  fileName: string | null;
  createMissingStructure: boolean;
  skipInvalid: boolean;
  balanceDate: string | null;
  rows: ConsumerImportRow[];
}

export interface ImportRowProblem { row: number; account: string | null; name: string | null; errors: string[]; warnings: string[] }

export interface ImportPreview {
  total: number; valid: number; invalid: number;
  newBarangays: number; newZones: number; newRoutes: number; newMeterBrands: number;
  meters: number; openingBalances: number; openingBalanceTotal: number;
  problemsTruncated: boolean; problems: ImportRowProblem[];
}

export interface ImportResult {
  batchId: string; repeated: boolean; total: number; imported: number; skipped: number;
  barangaysCreated: number; zonesCreated: number; routesCreated: number; meterBrandsCreated: number;
  metersCreated: number; openingBalances: number; openingBalanceTotal: number;
  problemsTruncated: boolean; problems: ImportRowProblem[];
}
