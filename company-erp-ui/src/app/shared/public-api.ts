// The shared component library, imported everywhere as '@erp/ui'.
//
// Every reusable UI element (buttons and their standard actions such as Save and Cancel, form controls, tables, dialogs,
// cards, alerts, page layouts) is an `erp-*` component that is exported from here. Features never build their own and never
// import CDK, Aria or an icon package directly; ESLint enforces it. If a feature needs something that is missing, add it
// here first. The first components arrive in Stage 2.
export {};
