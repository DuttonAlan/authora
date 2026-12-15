// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

import { api } from '../api.js';
import { badge, button, details, entityHeader, form, formatDate, formDialog, h, initials, pageHeader, panel } from '../dom.js';
import { auditLink, confirmed, emptyToNull, filteredTable, run } from './common.js';
import { selfAssertedWarning } from './user-attributes.js';

/**
 * The list of Scopes.
 * @param {object} context The context of the view.
 * @returns {Promise<HTMLElement>} The page.
 */
export async function list(context) {
    const scopes = await api('GET', '/scopes');

    return h('div', { class: 'stack' },
        pageHeader('Scopes', 'Clients may only request the Scopes an administrator allowed them.',
            context.can('scopes.create') ? button('New Scope', () => openCreate(context), 'primary') : null),
        filteredTable(context, {
            rows: scopes,
            columns: [
                { label: 'Scope', render: scope => h('span', { class: 'badge-row' }, h('code', { class: 'token', text: scope.name }), scope.isSystem ? badge('System') : null) },
                { label: 'Display name', render: scope => scope.displayName },
                { label: 'Description', class: 'secondary', render: scope => scope.description ?? '' }
            ],
            href: scope => `#/scopes/${scope.id}`,
            empty: 'No Scopes exist yet.',
            placeholder: 'Search by name or description',
            searchIn: scope => [scope.name, scope.displayName, scope.description],
            filters: [{
                name: 'kind',
                label: 'Kind',
                all: 'All kinds',
                options: [{ value: 'custom', label: 'Custom' }, { value: 'system', label: 'System' }],
                test: (scope, value) => scope.isSystem === (value === 'system')
            }]
        }));
}

function openCreate(context) {
    formDialog({
        title: 'New Scope',
        description: 'A permission that Clients can request for their Users.',
        content: close => form([
            { name: 'name', label: 'Name', required: true, maxLength: 100, help: 'The value Clients request, e.g. orders.read. It cannot be changed later.' },
            { name: 'displayName', label: 'Display name', required: true, maxLength: 100, help: 'Shown to Users on the consent screen.' },
            { name: 'description', label: 'Description', type: 'textarea', maxLength: 500, help: 'Shown to Users on the consent screen.' }
        ], 'Create Scope', async values => {
            const created = await run(
                () => api('POST', '/scopes', { ...values, description: emptyToNull(values.description) }),
                'The Scope was created.');

            if (created) {
                close();
                context.navigate(`/scopes/${created.id}`);
            }
        }, { onCancel: close })
    });
}

/**
 * The page of a Scope.
 * @param {object} context The context of the view.
 * @param {string} id The Id of the Scope.
 * @returns {Promise<HTMLElement>} The page.
 */
export async function detail(context, id) {
    const [scope, attributes] = await Promise.all([
        api('GET', `/scopes/${id}`),
        context.can('user-attributes.read') ? api('GET', '/user-attributes') : Promise.resolve(null)
    ]);

    const selfAsserted = (attributes ?? []).filter(attribute => attribute.isUserEditable && scope.releasedAttributes.includes(attribute.name));

    return h('div', { class: 'stack' },
        entityHeader({
            kind: scope.isSystem ? 'System Scope' : 'Scope',
            title: scope.displayName,
            subtitle: scope.description,
            monogram: initials(scope.displayName),
            id: scope.id,
            actions: [auditLink(context, 'scope', scope.id)]
        }),
        h('div', { class: 'grid' },
            panel('Scope', details([
                ['Name', h('code', { class: 'token', text: scope.name })],
                ['System Scope', scope.isSystem ? 'Yes, it cannot be deleted' : 'No'],
                ['Released attributes', scope.releasedAttributes.length === 0
                    ? 'None'
                    : h('span', { class: 'badge-row' }, scope.releasedAttributes.map(name => badge(name)))],
                ['Created', formatDate(scope.createdAt)],
                ['Modified', formatDate(scope.modifiedAt)]
            ]),
            selfAsserted.length > 0
                ? h('p', { class: 'panel-warning', role: 'note', text: selfAssertedWarning(selfAsserted.map(attribute => attribute.displayName)) })
                : null,
            context.can('scopes.delete') && !scope.isSystem ? deleteActions(context, scope) : null),
            context.can('scopes.update') ? panel('Edit', form([
                { name: 'displayName', label: 'Display name', required: true, value: scope.displayName, maxLength: 100 },
                { name: 'description', label: 'Description', type: 'textarea', value: scope.description ?? '', maxLength: 500 },
                attributes === null || attributes.length === 0 ? null : {
                    name: 'releasedAttributes',
                    label: 'Released User attributes',
                    type: 'checks',
                    value: scope.releasedAttributes,
                    options: attributes.map(attribute => ({ value: attribute.name, label: `${attribute.displayName} (${attribute.name})${attribute.isUserEditable ? ', edited by Users' : ''}` })),
                    help: 'Tokens with this Scope carry these claims: ID Tokens and UserInfo, and Access Tokens for APIs that serve the Scope. Users who allowed an application this Scope before are asked again before it gets an attribute you add.'
                }
            ].filter(field => field !== null), 'Save', values => run(() => api('PUT', `/scopes/${id}`, {
                displayName: values.displayName,
                description: values.description.trim(),
                releasedAttributes: values.releasedAttributes ?? null
            }), 'The Scope was saved.', context))) : null));
}

function deleteActions(context, scope) {
    const remove = async force => {
        const [label, question] = force
            ? ['Delete and remove', `Delete the Scope ${scope.name} and remove it from all Clients? Their Users lose access to it.`]
            : ['Delete Scope', `Delete the Scope ${scope.name}?`];

        if (await confirmed(label, question)) {
            run(() => api('DELETE', `/scopes/${scope.id}${force ? '?force=true' : ''}`), 'The Scope was deleted.')
                .then(result => result !== undefined && context.navigate('/scopes'));
        }
    };

    return h('div', { class: 'button-row panel-actions' },
        button('Delete Scope', () => remove(false), 'destructive'),
        button('Delete and remove from Clients', () => remove(true), 'destructive'));
}
