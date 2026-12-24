/** A column of a file. A header matches its label or a synonym, ignoring case, spaces and punctuation. */
export interface ImportColumn {
  /** What the API calls it. */
  field: string;
  label: string;
  synonyms?: string[];
  required?: boolean;
  /** Read when a file has it, but not in the template. */
  extra?: boolean;
}

export type ImportKindId =
  | "consumers" | "consumer-meters" | "consumer-balances"
  | "structure" | "classifications" | "meter-brands" | "meters" | "surcharges" | "penalties" | "discounts" | "rates"
  | "biller-payments";

export interface ImportKind {
  id: ImportKindId;
  title: string;
  subtitle: string;
  /** The permission that adding the same thing by hand takes. */
  permission: string;
  columns: ImportColumn[];
  /** Where the loaded records are seen. */
  list: { label: string; path: string };
  /** A consumer import: it can add the places and brands a file names. */
  consumers?: boolean;
  /** Payments from payment apps: they post to the consumers' ledgers. */
  payments?: boolean;
  /** The import that usually follows. */
  next?: ImportKindId;
  /** The file fills in a form there instead of loading. */
  formPath?: string;
}

const accountNo: ImportColumn = { field: "accountNo", label: "Account no.", synonyms: ["accountnumber", "acctno", "acctnumber", "account", "accountnum"] };
const consumerName: ImportColumn = { field: "name", label: "Name", synonyms: ["consumer", "consumername", "customer", "customername", "applicant", "fullname"] };
const METER_COLUMNS: ImportColumn[] = [
  { field: "meterNo", label: "Meter no.", synonyms: ["meternumber", "meter", "meterserial", "serialno", "serialnumber"] },
  { field: "meterBrand", label: "Meter brand", synonyms: ["brand", "metermake"] },
  { field: "meterSize", label: "Meter size", synonyms: ["size"] },
  { field: "initialReading", label: "Last reading", synonyms: ["previousreading", "presentreading", "lastmeterreading", "lastrdg", "previousrdg", "initialreading", "openingreading", "startreading", "startingreading", "initialrdg", "meterreading", "reading"] },
  { field: "meterInstalledDate", label: "Last reading date", synonyms: ["previousreadingdate", "readingdate", "meterinstalleddate", "installeddate", "installdate", "dateinstalled", "installationdate"] },
];
const BALANCE_COLUMNS: ImportColumn[] = [
  { field: "openingBalance", label: "Opening balance", synonyms: ["balance", "arrears", "outstanding", "amountdue", "beginningbalance", "totalbalance", "unpaidbalance"] },
  { field: "balanceDate", label: "Balance date", synonyms: ["balanceasof", "asof", "asofdate", "balanceasofdate"] },
];

/** The API names the cells of a master file by their headers. */
const column = (label: string, extra: Partial<ImportColumn> = {}): ImportColumn => ({ field: label, label, ...extra });
const required = { required: true };
const fromTo = [column("From", { synonyms: ["effectivefrom", "startdate"] }), column("To", { synonyms: ["effectiveto", "enddate"] })];
const amount = column("Amount", { required: true, synonyms: ["value", "percent"] });

export const IMPORT_KINDS: Record<ImportKindId, ImportKind> = {
  consumers: {
    id: "consumers", title: "Consumer details", permission: "waterworks:Data Import:Run", consumers: true, next: "consumer-meters",
    subtitle: "Adds new consumers: their names, addresses, classifications and routes. A file that also has meters and balances loads those too.",
    list: { label: "Consumers", path: "/consumers" },
    columns: [
      accountNo, { ...consumerName, required: true },
      { field: "address", label: "Address", synonyms: ["serviceaddress", "homeaddress"] },
      { field: "contactNo", label: "Contact no.", synonyms: ["contactnumber", "contact", "phone", "mobile", "mobileno"] },
      { field: "email", label: "Email", synonyms: ["emailaddress"] },
      { field: "careOf", label: "Care of", synonyms: ["co"] },
      { field: "classification", label: "Classification", required: true, synonyms: ["class", "rateclass", "category", "type", "consumertype"] },
      { field: "barangay", label: "Barangay", required: true, synonyms: ["brgy"] },
      { field: "zone", label: "Zone", required: true, synonyms: ["zonename"] },
      { field: "route", label: "Route", required: true, synonyms: ["book", "routename", "bookname"] },
      { field: "sequence", label: "Reading order", synonyms: ["sequence", "seq", "sequenceno", "order"] },
      { field: "state", label: "Status", synonyms: ["state", "accountstatus"] },
      { field: "latitude", label: "Latitude", synonyms: ["lat"] },
      { field: "longitude", label: "Longitude", synonyms: ["long", "lng", "lon"] },
      { field: "notes", label: "Notes", synonyms: ["note", "remarks"] },
      { field: "penaltyExempt", label: "Penalty exempt", synonyms: ["exemptfrompenalty", "nopenalty"] },
      { field: "vatExempt", label: "VAT exempt", synonyms: ["evatexempt", "exemptfromvat", "novat"] },
      { field: "flatRate", label: "Flat rate", synonyms: ["flatrateamount", "fixedrate", "monthlyflatrate"] },
      ...[...METER_COLUMNS, ...BALANCE_COLUMNS].map((c) => ({ ...c, extra: true })),
    ],
  },
  "consumer-meters": {
    id: "consumer-meters", title: "Meters and last readings", permission: "waterworks:Data Import:Run", consumers: true, next: "consumer-balances",
    subtitle: "Gives consumers already here their meter and its last reading. The template lists everyone still without a meter; rows you leave blank are skipped.",
    list: { label: "Consumers", path: "/consumers" },
    columns: [{ ...accountNo, required: true }, consumerName, ...METER_COLUMNS],
  },
  "consumer-balances": {
    id: "consumer-balances", title: "Unpaid balances", permission: "waterworks:Data Import:Run", consumers: true,
    subtitle: "Gives consumers already here the one total they still owe. The template lists everyone without a balance yet; rows you leave blank are skipped.",
    list: { label: "Consumers", path: "/consumers" },
    columns: [{ ...accountNo, required: true }, consumerName, { ...BALANCE_COLUMNS[0], required: true }, BALANCE_COLUMNS[1]],
  },
  structure: {
    id: "structure", title: "Barangays, zones and routes", permission: "waterworks:Structure:Create",
    subtitle: "One line per route. Leave Route, or Zone and Route, blank to add only the place above it.",
    list: { label: "Structure", path: "/structure" },
    columns: [column("Barangay", { required: true, synonyms: ["brgy"] }), column("Zone", { synonyms: ["zonename"] }), column("Route", { synonyms: ["book", "routename", "bookname"] })],
  },
  classifications: {
    id: "classifications", title: "Classifications", permission: "waterworks:Master Data:Create",
    subtitle: "The kinds of consumers, such as Residential. A blank code is made from the name.",
    list: { label: "Master data", path: "/master-data" },
    columns: [column("Name", { required: true, synonyms: ["classification"] }), column("Code"), column("Order", { synonyms: ["sortorder"] })],
  },
  "meter-brands": {
    id: "meter-brands", title: "Meter brands", permission: "waterworks:Master Data:Create",
    subtitle: "A blank code is made from the name.",
    list: { label: "Master data", path: "/master-data" },
    columns: [column("Name", { required: true, synonyms: ["brand", "meterbrand"] }), column("Code")],
  },
  meters: {
    id: "meters", title: "Meters", permission: "waterworks:Meter:Create",
    subtitle: "Spare meters, added as in stock. Meters already on consumers come in with Meters and last readings, on the Consumers page.",
    list: { label: "Meters", path: "/meters" },
    columns: [
      column("Meter no.", { required: true, synonyms: ["meternumber", "meter", "serialno", "serialnumber"] }),
      column("Meter brand", { synonyms: ["brand"] }), column("Meter size", { synonyms: ["size"] }), column("Remarks", { synonyms: ["notes"] }),
    ],
  },
  surcharges: {
    id: "surcharges", title: "Surcharges", permission: "waterworks:Rates:Create",
    subtitle: "A blank method is a fixed amount; a blank classification is every consumer. Other settings can be changed after.",
    list: { label: "Charges", path: "/charges/surcharges" },
    columns: [column("Name", required), column("Method"), amount, column("Classification"), column("Least amount", { synonyms: ["minamount", "minimum"] }), column("Most amount", { synonyms: ["maxamount", "maximum"] }), ...fromTo],
  },
  penalties: {
    id: "penalties", title: "Penalties", permission: "waterworks:Location Settings:Edit",
    subtitle: "They are charged from the next bills once loaded. A blank method is a percent; a blank repeat is once.",
    list: { label: "Charges", path: "/charges/penalties" },
    columns: [column("Name", required), column("Method"), amount, column("Grace days"), column("Repeat"), column("Cap percent"), column("Classification"), ...fromTo],
  },
  discounts: {
    id: "discounts", title: "Discount types", permission: "waterworks:Discount:Manage",
    subtitle: "A blank method is a percent; separate documents with commas. Combines says if it can be given with other discounts; blank is Yes, but No for senior and PWD. Other settings can be changed after.",
    list: { label: "Charges", path: "/charges/discounts" },
    columns: [
      column("Name", required), column("Code"), column("Method"), amount, column("Most consumption", { synonyms: ["maxconsumption"] }), column("Documents", { synonyms: ["requireddocuments"] }),
      column("Months valid", { synonyms: ["validitymonths"] }), column("Legal basis"), column("Needs ID number"), column("Combines"), ...fromTo,
    ],
  },
  rates: {
    id: "rates", title: "Rates", permission: "waterworks:Rates:Create", formPath: "/rates/new",
    subtitle: "Fills in the price lists of a new rate set.",
    list: { label: "Rates", path: "/rates" },
    columns: [
      column("Classification", { required: true, synonyms: ["class"] }), column("Meter size", { synonyms: ["size"] }), column("Up to", { synonyms: ["upto", "to", "limit"] }),
      column("Rate", { required: true, synonyms: ["rateperm3", "priceperm3"] }), column("Fixed amount", { synonyms: ["fixed", "minimumcharge", "fixedcharge"] }),
    ],
  },
  "biller-payments": {
    id: "biller-payments", title: "Payments from payment apps", permission: "waterworks:Cashiering:Receive", payments: true,
    subtitle: "Payments made through GCash and other apps where you are a biller. Copy them from the app's report into the template, one line per payment.",
    list: { label: "Payments", path: "/cashiering/payments" },
    columns: [
      column("Payment app", { required: true, synonyms: ["app", "biller", "channel", "paymentchannel", "source"] }),
      column("Reference no.", { required: true, synonyms: ["reference", "referencenumber", "refno", "refnumber", "transactionno", "transactionid"] }),
      column("Payment date", { required: true, synonyms: ["date", "datepaid", "transactiondate", "paiddate"] }),
      column("Account no.", { required: true, synonyms: ["accountnumber", "account", "acctno", "accountnum"] }),
      column("Amount", { required: true, synonyms: ["amountpaid", "billamount", "paymentamount"] }),
      column("Consumer name", { synonyms: ["name", "consumer", "customer", "customername", "accountname"] }),
      column("Paid by", { synonyms: ["payor", "payer", "payorname"] }),
    ],
  },
};

export const findImportKind = (id: string | undefined): ImportKind | undefined =>
  id && Object.hasOwn(IMPORT_KINDS, id) ? IMPORT_KINDS[id as ImportKindId] : undefined;

export const CONSUMER_IMPORTS: ImportKindId[] = ["consumers", "consumer-meters", "consumer-balances"];
