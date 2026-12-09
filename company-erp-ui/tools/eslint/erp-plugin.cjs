'use strict';

const { getTemplateParserServices } = require('@angular-eslint/utils');

/** Native element -> the shared component that replaces it. */
const REPLACEMENTS = {
  button: 'erp-button, or a standard action such as erp-save-button or erp-cancel-button',
  input: 'an erp-* form control such as erp-text-input, erp-checkbox or erp-switch',
  select: 'erp-select',
  textarea: 'erp-textarea',
  table: 'erp-data-table',
  dialog: 'ModalService with erp-modal or erp-form-modal (records open in the shared modal, see docs/adr/0015)',
};

/** @type {import('eslint').Rule.RuleModule} */
const noNativeControls = {
  meta: {
    type: 'problem',
    docs: {
      description:
        'Disallow native <button>, <input>, <select>, <textarea>, <table> and <dialog> outside the shared component library.',
    },
    schema: [],
    messages: {
      native:
        '<{{tag}}> is not allowed outside src/app/shared. Use {{replacement}} from @erp/ui; if it does not exist yet, add it to the shared library first.',
    },
  },
  create(context) {
    const parserServices = getTemplateParserServices(context);

    return {
      Element(node) {
        const tag = node.name.toLowerCase();
        if (!Object.hasOwn(REPLACEMENTS, tag)) {
          return;
        }

        context.report({
          loc: parserServices.convertElementSourceSpanToLoc(context, node),
          messageId: 'native',
          data: { tag, replacement: REPLACEMENTS[tag] },
        });
      },
    };
  },
};

/** Last path segments that mean "a page for creating or editing a record". */
const RECORD_FORM_SEGMENTS = new Set(['new', 'create', 'add', 'edit']);

/** Properties that make an object literal a route definition rather than some other object with a `path`. */
const ROUTE_KEYS = new Set(['component', 'loadComponent', 'loadChildren', 'children', 'redirectTo']);

const keyName = (property) =>
  property.type === 'Property' && !property.computed
    ? (property.key.name ?? (typeof property.key.value === 'string' ? property.key.value : undefined))
    : undefined;

/**
 * Modal-first records (docs/adr/0015): a record is created, edited and viewed in the shared modal over its list, so a feature has
 * no route such as `companies/new` or `companies/:id/edit`.
 *
 * @type {import('eslint').Rule.RuleModule}
 */
const noRecordFormRoutes = {
  meta: {
    type: 'problem',
    docs: { description: 'Disallow routes for creating or editing a record; records open in the shared modal.' },
    schema: [],
    messages: {
      route:
        "The route '{{path}}' is a page for creating or editing a record. Records open in the shared modal over their list: use defineRecordModal and erp-list-page from @erp/ui (docs/adr/0015). View and Edit are linked with ?view=<id> and ?edit=<id>.",
    },
  },
  create(context) {
    return {
      ObjectExpression(node) {
        const names = node.properties.map(keyName);
        if (!names.some((name) => ROUTE_KEYS.has(name))) {
          return;
        }

        const pathProperty = node.properties[names.indexOf('path')];
        const value = pathProperty?.value;
        const path =
          value?.type === 'Literal' && typeof value.value === 'string'
            ? value.value
            : value?.type === 'TemplateLiteral' && value.expressions.length === 0
              ? value.quasis[0].value.cooked
              : undefined;
        if (path === undefined) {
          return;
        }

        const last = path.split('/').filter(Boolean).at(-1);
        if (last !== undefined && RECORD_FORM_SEGMENTS.has(last.toLowerCase())) {
          context.report({ node: pathProperty, messageId: 'route', data: { path } });
        }
      },
    };
  },
};

module.exports = {
  meta: { name: 'erp', version: '1.1.0' },
  rules: { 'no-native-controls': noNativeControls, 'no-record-form-routes': noRecordFormRoutes },
};
