/**
 * The words of the product panel beside the sign-in form: what the product is, the three slides, and what is at the bottom. The words of the form itself
 * are in its template. The panel is the product's own: nothing an organization chooses in Settings changes it.
 */
export const PRODUCT_COPY = {
  panelLabel: 'About Quadfarm ERP',
  eyebrow: 'PROCUREMENT · HR · FINANCE',
  headline: 'One system for buying, people and money.',
  description: 'Approve purchases, manage your workforce and close the books in one ERP built for teams in the UAE and India.',
  carouselLabel: 'Product highlights',
  countriesLabel: 'Countries',
  countries: [
    { name: 'United Arab Emirates', flag: 'brand/flag-ae.svg', width: 24, height: 12 },
    { name: 'India', flag: 'brand/flag-in.svg', width: 24, height: 16 },
  ],
  legal: '© 2026 QuadFarm Digital Solutions · Abu Dhabi',
  websiteLink: 'Visit our website',
  newTab: 'opens in a new tab',

  // The slides. What they show is an illustration of the product, with made-up records.
  procurement: {
    name: 'Procurement',
    title: 'From purchase request to PO, without the chasing.',
    request: 'PR-2041 · Office laptops ×12',
    steps: ['Requested', 'Manager approved', 'Finance approved', 'PO issued'],
  },
  hr: {
    name: 'HR',
    title: 'Every employee, contract and leave in one record.',
    people: [
      { name: 'Ezrin Mriya', role: 'Accountant', status: 'Active', tone: 'success' },
      { name: 'Erik Tom', role: 'Site engineer', status: 'On leave', tone: 'info' },
      { name: 'Keylin Rose', role: 'Buyer', status: 'Document expiring in 14 days', tone: 'warning' },
    ],
  },
  finance: {
    name: 'Finance',
    title: 'Close the month with numbers you can trust.',
    invoices: 'Invoices this month',
    invoiceCount: '248',
    trend: [38, 52, 46, 66, 59, 84],
    trendLabel: 'Invoices over the last six months, rising',
    payables: 'Payables due this week',
    amounts: ['AED 184,200', '₹ 12,45,000'],
  },
} as const;
