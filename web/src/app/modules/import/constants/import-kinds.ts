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
  | "consumer-discounts" | "consumer-installments" | "consumer-deposits"
  | "biller-payments";

export interface ImportKind {
  id: ImportKindId;
  title: string;
  subtitle: string;
  /** The permission that adding the same thing by hand takes. */
  permission: string;
  /** Other permissions it takes besides. */
  alsoNeeds?: string[];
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
const limits = [column("Least amount", { synonyms: ["minamount", "minimum"] }), column("Most amount", { synonyms: ["maxamount", "maximum"] })];
const takenFrom = column("Taken from", { synonyms: ["appliesto", "base"] });
const billText = column("Bill text");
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
    subtitle: "A blank method is a fixed amount; a blank classification is every consumer. E-VAT is already there: change its rate on the E-VAT tab.",
    list: { label: "Charges", path: "/charges/surcharges" },
    columns: [column("Name", required), column("Method"), amount, column("Classification"), ...limits, ...fromTo, takenFrom],
  },
  penalties: {
    id: "penalties", title: "Penalties", permission: "waterworks:Location Settings:Edit",
    subtitle: "They are charged from the next bills once loaded. A blank method is a percent; a blank repeat is once.",
    list: { label: "Charges", path: "/charges/penalties" },
    columns: [column("Name", required), column("Method"), amount, column("Grace days"), column("Repeat"), column("Cap percent"), column("Classification"), ...fromTo, ...limits, billText],
  },
  discounts: {
    id: "discounts", title: "Discount types", permission: "waterworks:Discount:Manage",
    subtitle: "A blank method is a percent; separate documents with commas. Combines says if it can be given with other discounts; blank is Yes, but No for senior and PWD. Waived charges are surcharges already in Charges, separated with commas. No E-VAT says if a bill given the discount is not charged E-VAT; blank is No.",
    list: { label: "Charges", path: "/charges/discounts" },
    columns: [
      column("Name", required), column("Code"), column("Method"), amount, column("Most consumption", { synonyms: ["maxconsumption"] }), column("Documents", { synonyms: ["requireddocuments"] }),
      column("Months valid", { synonyms: ["validitymonths"] }), column("Legal basis"), column("Needs ID number"), column("Combines"), ...fromTo,
      column("Limit means"), takenFrom, column("Most per bill", { synonyms: ["maxperbill"] }), column("Waived charges", { synonyms: ["waives"] }), billText, column("No E-VAT", { synonyms: ["exemptsvat", "vatexempt", "novat"] }),
    ],
  },
  "consumer-discounts": {
    id: "consumer-discounts", title: "Discounts already given", permission: "waterworks:Discount:Approve", alsoNeeds: ["waterworks:Data Import:Run"],
    subtitle: "Consumers who already had a discount, such as seniors and PWD. They come in approved. Under Documents, write All if you have every document the discount needs, or name those you have, separated by commas. A blank Valid from is today; a blank Valid until follows the discount.",
    list: { label: "Discount enrollments", path: "/discounts" },
    columns: [
      column("Account no.", { ...required, synonyms: accountNo.synonyms }), column("Name", { synonyms: consumerName.synonyms }),
      column("Discount", { ...required, synonyms: ["discounttype", "discountname"] }), column("ID number", { synonyms: ["idno", "seniorid", "oscaid", "pwdid"] }),
      column("Beneficiary", { synonyms: ["beneficiaryname"] }), column("Documents", { synonyms: ["documentsreceived", "documentsonfile"] }),
      column("Valid from", { synonyms: ["from", "startdate"] }), column("Valid until", { synonyms: ["validto", "to", "expiry", "expirydate", "renewaldate"] }), column("Notes", { synonyms: ["note", "remarks"] }),
    ],
  },
  "consumer-installments": {
    id: "consumer-installments", title: "Installments still being paid", permission: "waterworks:Consumer:Edit",
    subtitle: "Connection fees, repairs and promissory notes paid a part per bill. Enter only the bills still left, or Until stopped if it has no end. Don't include these amounts in the unpaid balance, or they are charged twice. A blank Start date is today.",
    list: { label: "Consumers", path: "/consumers" },
    columns: [
      column("Account no.", { ...required, synonyms: accountNo.synonyms }), column("Name", { synonyms: consumerName.synonyms }),
      column("What it is for", { ...required, synonyms: ["charge", "chargename", "installment", "description", "particulars"] }),
      column("Amount per bill", { ...required, synonyms: ["amount", "monthlyamount", "installmentamount", "monthly"] }),
      column("Bills left", { ...required, synonyms: ["billsremaining", "remainingbills", "monthsleft", "remainingmonths", "bills"] }),
      column("Start date", { synonyms: ["from", "startson"] }), column("Notes", { synonyms: ["note", "remarks"] }),
    ],
  },
  "consumer-deposits": {
    id: "consumer-deposits", title: "Deposits already held", permission: "waterworks:Data Import:Run",
    subtitle: "Deposits consumers paid before you used Water Works. They charge nothing: they show as held, and are used or given back when the account is closed. Enter only what you still hold. A blank What it is for is Meter deposit.",
    list: { label: "Deposits", path: "/deposits" },
    columns: [
      column("Account no.", { ...required, synonyms: accountNo.synonyms }), column("Name", { synonyms: consumerName.synonyms }),
      column("What it is for", { synonyms: ["deposittype", "description", "particulars"] }), column("Amount", { ...required, synonyms: ["deposit", "depositamount", "amountheld"] }),
      column("Date received", { synonyms: ["date", "datepaid", "receiveddate", "paymentdate"] }), column("Receipt no.", { synonyms: ["receiptnumber", "orno", "ornumber", "receipt", "reference"] }),
      column("Notes", { synonyms: ["note", "remarks"] }),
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
    subtitle: "Payments made through GCash and other apps where you are a biller. Copy them from the app's report into the template, one line per payment. The account number decides who is credited; the name is checked against it.",
    list: { label: "Payments", path: "/cashiering/payments" },
    columns: [
      column("Payment app", { required: true, synonyms: ["app", "biller", "channel", "paymentchannel", "source"] }),
      column("Account no.", { required: true, synonyms: ["accountnumber", "account", "acctno", "accountnum"] }),
      column("Consumer name", { synonyms: ["name", "consumer", "customer", "customername", "accountname"] }),
      column("Amount", { required: true, synonyms: ["amountpaid", "billamount", "paymentamount"] }),
      column("Payment date", { required: true, synonyms: ["date", "datepaid", "transactiondate", "paiddate"] }),
      column("Reference no.", { required: true, synonyms: ["reference", "referencenumber", "refno", "refnumber", "transactionno", "transactionid"] }),
      column("Paid by", { synonyms: ["payor", "payer", "payorname"] }),
    ],
  },
};

export const findImportKind = (id: string | undefined): ImportKind | undefined =>
  id && Object.hasOwn(IMPORT_KINDS, id) ? IMPORT_KINDS[id as ImportKindId] : undefined;

export const CONSUMER_IMPORTS: ImportKindId[] = ["consumers", "consumer-meters", "consumer-balances", "consumer-installments", "consumer-discounts", "consumer-deposits"];
