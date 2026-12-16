// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

import { api } from '../api.js';
import { form, h, hint, pageHeader, panel, toast } from '../dom.js';
import { auditLink, confirmed, run } from './common.js';

const methods = ['passwordEnabled', 'emailCodeEnabled', 'passkeyEnabled'];

// The usual choices. Each sets the ways to sign in and no code by email after the password; everything else is Custom.
const presets = [
    { value: 'password', label: 'Password', on: ['passwordEnabled'], help: 'Users enter their email address and password.' },
    { value: 'email-code', label: 'Code by email', on: ['emailCodeEnabled'], help: 'No passwords: Users enter their email address and get a code at it.' },
    {
        value: 'password-passkey', label: 'Password or passkey', on: ['passwordEnabled', 'passkeyEnabled'],
        help: 'Users choose. Start here if you want to switch to passkeys, so everyone can add one first.'
    },
    {
        value: 'passkey', label: 'Passkey only', on: ['passkeyEnabled'],
        help: 'Users sign in with their fingerprint, face or device PIN. Users without a passkey need a setup link from you.'
    }
];

const custom = 'custom';

/**
 * How Users sign in: which ways are on, and when a second step is needed.
 * @param {object} context The context of the view.
 * @returns {Promise<HTMLElement>} The page.
 */
export async function show(context) {
    const policy = await api('GET', '/sign-in-policy');
    const disabled = !context.can('sign-in-policy.update');
    const needsEmail = policy.emailEnabled ? '' : ' Needs email delivery, which is not configured.';

    const element = form([
        {
            name: 'preset', label: 'Users sign in with', type: 'choices', value: presetOf(policy), disabled,
            options: [
                ...presets.map(preset => {
                    const unavailable = preset.on.includes('emailCodeEnabled') && !policy.emailEnabled;

                    return { ...preset, help: unavailable ? `${preset.help}${needsEmail}` : preset.help, disabled: unavailable && presetOf(policy) !== preset.value };
                }),
                { value: custom, label: 'Custom', help: 'Combine the ways yourself, or add a code by email after the password.' }
            ]
        },
        {
            name: 'passwordEnabled', label: 'Email and password', type: 'checkbox', value: policy.passwordEnabled, disabled,
            help: 'Users enter their email address and password.'
        },
        {
            name: 'emailCodeEnabled', label: 'Email and code', type: 'checkbox', value: policy.emailCodeEnabled,
            disabled: disabled || (!policy.emailEnabled && !policy.emailCodeEnabled),
            help: `Users get a code at their verified email address instead of entering a password.${needsEmail}`
        },
        {
            name: 'passkeyEnabled', label: 'Passkey', type: 'checkbox', value: policy.passkeyEnabled, disabled,
            help: 'Users sign in with a passkey alone. It counts as both steps. Some passkeys added before you turn this on may only work as a second step.'
        },
        {
            name: 'emailCodeAfterPassword', label: 'Send a code by email after the password', type: 'checkbox', value: policy.emailCodeAfterPassword,
            disabled: disabled || (!policy.emailEnabled && !policy.emailCodeAfterPassword),
            help: `For Users without an authenticator app or passkey. It does not count as multi-factor authentication, because whoever controls the mailbox can also reset the password.${needsEmail}`
        },
        {
            name: 'requireMfa', label: 'Require a second step for everyone', type: 'checkbox', value: policy.requireMfa, disabled,
            help: 'Users without an authenticator app or passkey set one up at their next sign-in. Otherwise only Users who have one are asked for it.'
        }
    ], 'Save', values => save(context, values));

    // The checkboxes hold the settings. A preset only sets them; they are shown for Custom.
    const boxes = element.elements;
    const showCustom = () => {
        for (const name of [...methods, 'emailCodeAfterPassword']) {
            boxes[name].closest('.field').hidden = boxes.preset.value !== custom;
        }
    };

    element.addEventListener('change', event => {
        const preset = event.target.name === 'preset' ? presets.find(candidate => candidate.value === event.target.value) : null;

        // Custom changes nothing, so it starts from what was chosen before.
        if (preset) {
            methods.forEach(name => { boxes[name].checked = preset.on.includes(name); });
        }

        if (preset || !boxes.passwordEnabled.checked) {
            boxes.emailCodeAfterPassword.checked = false;
        }

        showCustom();
    });

    showCustom();

    if (disabled) {
        element.querySelector('button[type="submit"]').hidden = true;
    }

    return h('div', { class: 'stack' },
        pageHeader('Sign-in', 'How every User signs in, also to this admin interface.',
            auditLink(context, 'sign-in-policy', '00000000-0000-0000-0000-000000000001')),
        panel('Ways to sign in',
            hint('Changes apply from the next sign-in on. Accounts at identity providers are turned on and off under Identity providers.'),
            element));
}

function presetOf(policy) {
    const matches = preset => methods.every(name => policy[name] === preset.on.includes(name));

    return policy.emailCodeAfterPassword ? custom : presets.find(matches)?.value ?? custom;
}

async function save(context, { preset: _, ...values }) {
    let preview;

    try {
        preview = await api('POST', '/sign-in-policy/preview', values);
    } catch (error) {
        toast(error.message, 'error');

        return;
    }

    const count = preview.usersWithoutSignIn;

    if (count > 0 && !await confirmed('Save', `Save these settings? ${count} ${count === 1 ? 'User has' : 'Users have'} no way to sign in with them and will need a setup link, which you send on the page of each User.`)) {
        return;
    }

    await run(() => api('PUT', '/sign-in-policy', values), 'The sign-in settings were saved.', context);
}
