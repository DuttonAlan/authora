// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

import { api } from '../api.js';
import { badge, button, details, entityHeader, form, formatDate, formDialog, h, hint, initials, pageHeader, panel } from '../dom.js';
import { auditLink, confirmed, emptyToNull, filteredTable, run } from './common.js';

/** The types of values, as the API names them. */
export const types = [
    { value: 'String', label: 'Text' },
    { value: 'Number', label: 'Number' },
    { value: 'Boolean', label: 'Yes or no' },
    { value: 'Date', label: 'Date' },
    { value: 'StringList', label: 'List of texts' }
];

/**
 * The label of a type.
 * @param {string} type The type, e.g. "StringList".
 * @returns {string} The label, e.g. "List of texts".
 */
export function typeLabel(type) {
    return types.find(candidate => candidate.value === type)?.label ?? type;
}

/**
 * The warning for an attribute that Users may edit and a Scope releases: applications must not trust its value.
 * @param {string[]} names The Display Names or Names of the attributes.
 * @returns {string} The warning.
 */
export function selfAssertedWarning(names) {
    return `Users choose the value of ${names.join(', ')} themselves, and applications receive it as a claim. Make sure that no application uses it to decide what a User may do.`;
}

const isText = type => type === 'String' || type === 'StringList';

/**
 * The list of custom User attributes.
 * @param {object} context The context of the view.
 * @returns {Promise<HTMLElement>} The page.
 */
export async function list(context) {
    const attributes = await api('GET', '/user-attributes');

    return h('div', { class: 'stack' },
        pageHeader('User attributes', 'Your own fields on Users, e.g. a department. Scopes release them to applications as claims.',
            context.can('user-attributes.manage') ? button('New attribute', () => openCreate(context), 'primary') : null),
        filteredTable(context, {
            rows: attributes,
            columns: [
                { label: 'Claim', render: attribute => h('code', { class: 'token', text: attribute.name }) },
                { label: 'Display name', render: attribute => attribute.displayName },
                { label: 'Type', render: attribute => typeLabel(attribute.type) },
                { label: 'Edited by', render: attribute => attribute.isUserEditable ? badge('Users', 'ok') : badge('Administrators') },
                { label: 'Released by', class: 'secondary', render: attribute => attribute.scopes.length === 0 ? 'No Scope' : attribute.scopes.join(', ') }
            ],
            href: attribute => `#/user-attributes/${attribute.id}`,
            empty: 'No User attributes are defined yet.',
            placeholder: 'Search by name',
            searchIn: attribute => [attribute.name, attribute.displayName, attribute.description],
            filters: [{
                name: 'editable',
                label: 'Edited by',
                all: 'Everyone',
                options: [{ value: 'users', label: 'Users' }, { value: 'administrators', label: 'Only administrators' }],
                test: (attribute, value) => attribute.isUserEditable === (value === 'users')
            }]
        }));
}

function openCreate(context) {
    formDialog({
        title: 'New User attribute',
        description: 'A field on every User. Release it with a Scope so applications get it as a claim.',
        content: close => form([
            {
                name: 'name', label: 'Claim name', required: true, maxLength: 100,
                help: 'The name of the claim, e.g. department. Not a standard claim such as email, or one that applications use for authorization such as role. It cannot be changed later.'
            },
            { name: 'displayName', label: 'Display name', required: true, maxLength: 100, help: 'Shown on the account page and here.' },
            { name: 'type', label: 'Type', type: 'select', value: 'String', options: types, help: 'It cannot be changed later.' },
            { name: 'description', label: 'Description', type: 'textarea', maxLength: 500, help: 'Shown as help on the account page.' },
            { name: 'isUserEditable', label: 'Users may change it on their account page', type: 'checkbox', value: false, help: 'Applications must not use such an attribute to decide what a User may do.' },
            { name: 'pattern', label: 'Pattern', maxLength: 500, advanced: true, help: 'Only for texts: a regular expression (.NET) the whole value must match, e.g. [A-Z]{2}-\\d{4}.' },
            { name: 'maxLength', label: 'Maximum length', type: 'number', min: 1, max: 1000, advanced: true, help: 'Only for texts: at most 1000 characters.' }
        ], 'Create attribute', async values => {
            const created = await run(() => api('POST', '/user-attributes', {
                name: values.name.trim(),
                displayName: values.displayName,
                type: values.type,
                description: emptyToNull(values.description),
                isUserEditable: values.isUserEditable,
                pattern: isText(values.type) ? emptyToNull(values.pattern) : null,
                maxLength: isText(values.type) ? values.maxLength : null
            }), 'The attribute was created.');

            if (created) {
                close();
                context.navigate(`/user-attributes/${created.id}`);
            }
        }, { onCancel: close })
    });
}

/**
 * The page of a custom User attribute.
 * @param {object} context The context of the view.
 * @param {string} id The Id of the attribute.
 * @returns {Promise<HTMLElement>} The page.
 */
export async function detail(context, id) {
    const attribute = await api('GET', `/user-attributes/${id}`);
    const canManage = context.can('user-attributes.manage');
    const text = isText(attribute.type);

    return h('div', { class: 'stack' },
        entityHeader({
            kind: 'User attribute',
            title: attribute.displayName,
            subtitle: attribute.description,
            monogram: initials(attribute.displayName),
            id: attribute.id,
            actions: [auditLink(context, 'user-attribute', attribute.id)]
        }),
        h('div', { class: 'grid' },
            panel('Attribute', details([
                ['Claim name', h('code', { class: 'token', text: attribute.name })],
                ['Type', typeLabel(attribute.type)],
                ['Edited by', attribute.isUserEditable ? 'Users and administrators' : 'Only administrators'],
                text ? ['Pattern', attribute.pattern ? h('code', { text: attribute.pattern }) : 'None'] : null,
                text ? ['Maximum length', String(attribute.maxLength ?? 1000)] : null,
                ['Users with a value', String(attribute.userCount ?? 0)],
                ['Released by', attribute.scopes.length === 0
                    ? 'No Scope'
                    : h('span', { class: 'badge-row' }, attribute.scopes.map(scope => badge(scope)))],
                ['Created', formatDate(attribute.createdAt)],
                ['Modified', formatDate(attribute.modifiedAt)]
            ].filter(entry => entry !== null)),
            hint('Choose which Scopes release the attribute on the page of each Scope.'),
            attribute.isUserEditable && attribute.scopes.length > 0
                ? h('p', { class: 'panel-warning', role: 'note', text: selfAssertedWarning([attribute.displayName]) })
                : null,
            canManage ? deleteActions(context, attribute) : null),
            canManage ? panel('Edit', form([
                { name: 'displayName', label: 'Display name', required: true, value: attribute.displayName, maxLength: 100 },
                { name: 'description', label: 'Description', type: 'textarea', value: attribute.description ?? '', maxLength: 500 },
                { name: 'isUserEditable', label: 'Users may change it on their account page', type: 'checkbox', value: attribute.isUserEditable, help: 'Applications must not use such an attribute to decide what a User may do.' },
                attribute.userCount > 0 ? {
                    name: 'clearValues', label: `Remove the current value from ${attribute.userCount} User(s)`, type: 'checkbox', value: false,
                    help: 'Only while Users may not change it. Also removes values an administrator set. Values that Users entered earlier and that stay look as if an administrator had set them, to Users and to applications.'
                } : null,
                text ? { name: 'pattern', label: 'Pattern', value: attribute.pattern ?? '', maxLength: 500, help: 'Applies to values set from now on.' } : null,
                text ? { name: 'maxLength', label: 'Maximum length', type: 'number', value: attribute.maxLength ?? '', min: 1, max: 1000, help: 'Empty for 1000. Applies to values set from now on.' } : null
            ].filter(field => field !== null), 'Save', async values => {
                // The server refuses to remove the values while Users may still enter new ones.
                const clearValues = values.clearValues === true;

                if (clearValues && !values.isUserEditable
                    && !await confirmed('Remove values', `Remove the value of ${attribute.displayName} from ${attribute.userCount} User(s)? This cannot be undone.`)) {
                    return;
                }

                await run(() => api('PUT', `/user-attributes/${id}`, {
                    displayName: values.displayName,
                    description: values.description.trim(),
                    isUserEditable: values.isUserEditable,
                    pattern: text ? values.pattern.trim() : null,
                    maxLength: text ? values.maxLength ?? 0 : null,
                    clearValues
                }), 'The attribute was saved.', context);
            })) : null));
}

function deleteActions(context, attribute) {
    const remove = async () => {
        if (await confirmed('Delete attribute', `Delete the attribute ${attribute.name}? Its value is removed from every User, and applications no longer get the claim.`)) {
            run(() => api('DELETE', `/user-attributes/${attribute.id}`), 'The attribute was deleted.')
                .then(result => result !== undefined && context.navigate('/user-attributes'));
        }
    };

    return h('div', { class: 'button-row panel-actions' }, button('Delete attribute', remove, 'destructive'));
}
