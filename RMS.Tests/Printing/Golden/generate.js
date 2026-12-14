// Regenerates escpos.json from the browser's print builders (src/lib/qzPrinter.ts), so the C#
// renderer is tested against what the frontend really sends to QZ Tray.
//   node RMS.Tests/Printing/Golden/generate.js <path-to-frontend>
const fs = require("fs");
const path = require("path");
const Module = require("module");

const frontend = path.resolve(process.argv[2] || "../rms-frontend/rms-frontend");
const ts = require(path.join(frontend, "node_modules", "typescript"));

const compile = (file) => {
  const js = ts.transpileModule(fs.readFileSync(file, "utf8"), {
    compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022, esModuleInterop: true },
  }).outputText;
  const m = new Module(file, null);
  m.filename = file;
  m.paths = Module._nodeModulePaths(path.dirname(file));
  m._compile(js, file);
  return m.exports;
};

// A stand-in for QZ Tray that keeps what would have been printed.
let sent = null;
const qz = {
  websocket: { isActive: () => true },
  printers: { find: async (name) => name },
  configs: { create: () => ({}) },
  print: async (_config, data) => { sent = data.join(""); },
};

const load = Module._load;
Module._load = function (request, ...rest) {
  if (request === "qz-tray") return qz;
  if (request === "@/src/lib/dateTime") return compile(path.join(frontend, "src/lib/dateTime.ts"));
  return load.call(this, request, ...rest);
};

const printer = compile(path.join(frontend, "src/lib/qzPrinter.ts"));

const ticket = {
  kotid: 41, dailyKOTNumber: 7, dailyOrderNumber: 23, station: "Kitchen", orderType: "DineIn",
  tableNumber: "T4", sentAt: "2026-12-10T08:35:00Z", status: "New",
  items: [
    {
      menuItemName: "Chicken Kottu", quantity: 2, modifiers: ["Extra cheese", "No\u00A0ice\u2007and\u202Fno straw", "No onion please and also a very long modifier name that wraps"],
      specialInstructions: "Less spicy – guest is “allergic” to chilli’s seeds ", isVoided: false,
    },
    { menuItemName: "Crème brûlée කො", quantity: 1, modifiers: [], specialInstructions: null, isVoided: true },
    { menuItemName: "A dish with a name far too long to fit on the narrow paper roll at all", quantity: 11, modifiers: [], specialInstructions: "line one\nline two", isVoided: false },
  ],
};
// Takeaway, no table, just after midnight in Colombo.
const takeaway = { ...ticket, station: "Bar", orderType: "Takeaway", tableNumber: null, sentAt: "2026-12-09T18:35:00Z",
  items: [{ menuItemName: "Lime Juice", quantity: 3, modifiers: [], specialInstructions: "", isVoided: false }] };

const receipt = {
  invoiceNumber: "INV-2026-000123", dailyOrderNumber: 23, restaurantName: "Café Lanka", issuedAt: "2026-12-10T09:05:00Z",
  orderType: "DineIn", tableNumber: "T4", paymentMethod: "Cash",
  lineItems: [
    { menuItemName: "Chicken Kottu", quantity: 2, unitPrice: 1250.0, lineTotal: 2700.0, isVoided: false,
      modifiers: [{ name: "Extra cheese", quantity: 2, priceAtOrder: 50 }, { name: "Egg", quantity: 1, priceAtOrder: 0 }] },
    { menuItemName: "Soup", quantity: 1, unitPrice: 450.5, lineTotal: 0, isVoided: true, modifiers: [] },
  ],
  subtotal: 2700.0, discountAmount: 270.0, taxRate: 15.0, taxAmount: 364.5, reservationFee: 500.0, grandTotal: 1234567.5,
  orderFullyPaid: true, paymentAmount: 1234567.5, remainingBalance: 0, refunds: [], totalRefunded: 0, netPaid: 1234567.5,
};
const partial = { ...receipt, invoiceNumber: "", restaurantName: "", orderType: "Takeaway", tableNumber: null,
  paymentMethod: "Card", discountAmount: 0, taxRate: 8.25, reservationFee: 0, grandTotal: 3000.0,
  orderFullyPaid: false, paymentAmount: 1000.0, remainingBalance: 2000.0,
  refunds: [{ amount: 100.0, reason: "Wrong drink served to the guest at the counter by mistake" }, { amount: 5.5, reason: null }],
  totalRefunded: 105.5, netPaid: 894.5 };
// Cash received and change, printed at payment time: one payment, a part payment, and the closing
// payment of a split order.
const cash = { ...receipt, grandTotal: 800, paymentAmount: 800, netPaid: 800, splitPaymentCount: 1,
  cashReceived: 1000, changeDue: 200 };
const cashPart = { ...partial, paymentMethod: "Cash", refunds: [], totalRefunded: 0, netPaid: 1000.0,
  splitPaymentCount: 1, cashReceived: 5000, changeDue: 4000 };
const cashFinalSplit = { ...cash, paymentAmount: 500, netPaid: 500, splitPaymentCount: 2,
  cashReceived: 500, changeDue: 0 };

// One voided item of the dine-in ticket (with wrapped modifiers) and of the takeaway one.
const voidedAt = "2026-12-10T08:50:00Z";
const voidDineIn = { ...ticket, items: [{ ...ticket.items[0], orderItemID: 7, isVoided: true, voidedAt }] };
const voidTakeaway = { ...takeaway, items: [{ ...ticket.items[2], orderItemID: 8, isVoided: true, voidedAt }] };

(async () => {
  const cases = [];
  const add = async (name, kind, format, input, extra, run) => {
    sent = null;
    await run({ printerName: "XP-80", format });
    cases.push({ name: `${name} ${format}`, kind, format, ...extra, input, expected: Buffer.from(sent, "latin1").toString("base64") });
  };

  for (const format of ["Thermal80mm", "Thermal58mm"]) {
    for (const [name, t, restaurantName, isReprint] of [["dine-in", ticket, "Café Lanka", false], ["takeaway reprint", takeaway, "", true]]) {
      await add(`kot ${name}`, "kot", format, t, { restaurantName, isReprint },
        (target) => printer.printKitchenTicket(t, target, { restaurantName, isReprint }));
      await add(`cancel ${name}`, "cancel", format, t, { restaurantName },
        (target) => printer.printCancelledSlip(t, target, { restaurantName }));
    }
    for (const [name, r] of [["full", receipt], ["partial with refunds", partial], ["cash", cash], ["cash part payment", cashPart], ["cash final split", cashFinalSplit]]) {
      await add(`receipt ${name}`, "receipt", format, r, {}, (target) => printer.printReceipt(r, target, "job"));
    }
    for (const [name, t] of [["dine-in", voidDineIn], ["takeaway", voidTakeaway]]) {
      await add(`void ${name}`, "void", format, t, { restaurantName: "Café Lanka" },
        (target) => printer.printVoidSlip(t, t.items[0], target, { restaurantName: "Café Lanka" }));
    }
    await add("test page", "test", format, null, {}, (target) => printer.testPrint("Kitchen", target));
  }

  fs.writeFileSync(path.join(__dirname, "escpos.json"), JSON.stringify(cases, null, 1) + "\n");
  console.log(`${cases.length} cases written`);
})();
