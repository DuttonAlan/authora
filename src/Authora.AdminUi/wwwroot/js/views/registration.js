// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

import { api } from '../api.js';
import { form, h, hint, pageHeader, panel } from '../dom.js';
import { auditLink, confirmed, run } from './common.js';

/**
 * Whether people can create their own account on the sign-in pages, whether new accounts wait for approval, and
 * whether Users can delete their account.
 * @param {object} context The context of the view.
 * @returns {Promise<HTMLElement>} The page.
 */
export async function show(context) {
    const policy = await api('GET', '/registration-policy');
    const disabled = !context.can('registration.update');
    const needsEmail = policy.emailEnabled ? '' : ' Needs email delivery, which is not configured.';

    const element = form([
        {
            name: 'enabled', label: 'Let people create an account', type: 'checkbox', value: policy.enabled,
            disabled: disabled || (!policy.emailEnabled && !policy.enabled),
            help: `The sign-in page links to a registration form. The account is created once the person opens the link sent to their email address.${needsEmail}`
        },
        {
            name: 'requireApproval', label: 'Require approval by an administrator', type: 'checkbox', value: policy.requireApproval, disabled,
            help: 'New accounts cannot sign in until an administrator approves them on the page of the User. Users awaiting approval are listed under Users.'
        },
        {
            name: 'allowAccountDeletion', label: 'Let Users delete their account', type: 'checkbox', value: policy.allowAccountDeletion, disabled,
            help: 'Signed-in Users can delete their own account on their account page, after confirming it is them. Applies to every User, also those created by an administrator. The last administrator cannot delete themselves.'
        }
    ], 'Save', values => save(context, policy, values));

    if (disabled) {
        element.querySelector('button[type="submit"]').hidden = true;
    }

    return h('div', { class: 'stack' },
        pageHeader('Registration', 'Whether people can create their own account, and delete it.',
            auditLink(context, 'registration-policy', '00000000-0000-0000-0000-000000000002')),
        panel('Self-registration',
            hint('Changes apply at once. While registration is off, links sent earlier stop working. Registrations use the ways to sign in set under Sign-in: with passwords on, people choose one.'),
            policy.enabled && !policy.emailEnabled
                ? h('p', { class: 'error', role: 'alert', text: 'Registration is on, but not offered, because email delivery is not configured.' })
                : null,
            element));
}

async function save(context, policy, values) {
    if (values.enabled && !policy.enabled && !values.requireApproval
        && !await confirmed('Save', 'Let anyone create an account without approval? New accounts can sign in to every application that does not check Roles or Groups.')) {
        return;
    }

    await run(() => api('PUT', '/registration-policy', values), 'The registration settings were saved.', context);
}
