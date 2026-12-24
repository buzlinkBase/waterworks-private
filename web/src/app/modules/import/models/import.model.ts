/** One line of a file: its cells as text, by column. The API reads numbers and dates itself. */
export interface ImportRow { row: number; cells: Record<string, string | null> }

export interface ImportRequest {
  key: string;
  fileName: string | null;
  skipInvalid: boolean;
  rows: ImportRow[];
  /** The consumer imports only. */
  createMissingStructure: boolean;
  balanceDate: string | null;
}

export interface ImportRowProblem { row: number; account: string | null; name: string | null; errors: string[]; warnings: string[] }

/** What a file holds for one payment app. */
export interface AppTotal { name: string; count: number; amount: number }

/** A payment that would post, and what it does to the consumer's balance. */
export interface PaymentLine {
  row: number; appName: string; reference: string; date: string; accountNo: string; consumerName: string;
  amount: number; balanceBefore: number; balanceAfter: number; advance: number;
}

/** What loading would do. The optional figures come with the consumer imports. */
export interface ImportPreview {
  total: number; valid: number; invalid: number; unchanged: number; problems: ImportRowProblem[];
  newBarangays?: number; newZones?: number; newRoutes?: number; newMeterBrands?: number;
  meters?: number; openingBalances?: number; openingBalanceTotal?: number;
  paymentTotal?: number; byApp?: AppTotal[]; payments?: PaymentLine[];
}

export interface ImportResult {
  repeated: boolean; total: number; imported: number; skipped: number; unchanged: number; problems: ImportRowProblem[];
  barangaysCreated?: number; zonesCreated?: number; routesCreated?: number; meterBrandsCreated?: number;
  metersCreated?: number; openingBalances?: number; openingBalanceTotal?: number;
  paymentTotal?: number; byApp?: AppTotal[]; firstNumber?: string; lastNumber?: string;
}
