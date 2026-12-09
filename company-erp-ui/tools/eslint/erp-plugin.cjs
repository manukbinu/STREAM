'use strict';

const { getTemplateParserServices } = require('@angular-eslint/utils');

/** Native element -> the shared component that replaces it. */
const REPLACEMENTS = {
  button: 'erp-button, or a standard action such as erp-save-button or erp-cancel-button',
  input: 'an erp-* form control such as erp-text-input, erp-checkbox or erp-switch',
  select: 'erp-select',
  textarea: 'erp-textarea',
  table: 'erp-data-table',
};

/** @type {import('eslint').Rule.RuleModule} */
const noNativeControls = {
  meta: {
    type: 'problem',
    docs: {
      description:
        'Disallow native <button>, <input>, <select>, <textarea> and <table> outside the shared component library.',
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

module.exports = {
  meta: { name: 'erp', version: '1.0.0' },
  rules: { 'no-native-controls': noNativeControls },
};
