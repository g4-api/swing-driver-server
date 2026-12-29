import {
    getElement,
    newElement,
    setOptions
} from './elements.js';

import { newIcon } from './icons.js';
import { connectTabs } from './tabs.js';

import { KEYS } from '../services/action-catalog.js';

// The ways to find a control, by the names that WebDriver gives them.
const STRATEGIES = ['xpath', 'id', 'css selector', 'tag name'];

// The kinds of a member call and their names for a person.
const MEMBER_KINDS = [
    { text: 'Method', value: 'method' },
    { text: 'Read property', value: 'getProperty' },
    { text: 'Write property', value: 'setProperty' }
];

// The commands that work on a window, also when the window itself is selected.
const WINDOW_BUTTONS = ['invoke-menu', 'maximize-window', 'switch-window'];

/**
 * Shows everything about the selected control and runs the commands on it.
 */
export class DetailsPanel {
    /**
     * Connects the panel with the inspector.
     *
     * @param {object} inspector - The inspector, which holds the state and runs the commands.
     */
    constructor(inspector) {
        this.inspector = inspector;
        this.actionText = getElement('action-text');
        this.filter = getElement('property-filter');
        this.showAll = getElement('show-all');

        // Fill the lists that never change, and then connect the buttons that read them.
        connectTabs(document.querySelector('.workspace [role="tablist"]'));
        setOptions(getElement('key'), KEYS.map(({ name }) => ({ text: name, value: name })), '');
        setOptions(getElement('member-kind'), MEMBER_KINDS, '');
        setOptions(getElement('test-strategy'), STRATEGIES.map((name) => ({ text: name, value: name })), '');
        this.connectCommands();
        this.updateCommands();
    }

    /** Shows the locators that the driver has checked. */
    showLocators() {
        const { locatorHint, locators } = this.inspector.state;

        getElement('locator-hint').textContent = locatorHint;
        getElement('locator-list').replaceChildren(...locators.map((locator) => this.newLocatorCard(locator)));
    }

    /** Shows the attributes that pass the switch and the filter. */
    showProperties() {
        // Search the names and the values, because the user can know either of them.
        const filter = this.filter.value.trim().toLowerCase();
        const properties = this.inspector.state.snapshot?.properties ?? [];
        const rows = properties
            .filter((property) => this.showAll.checked || property.isBasic)
            .filter(({ name, value }) => `${name}\n${value}`.toLowerCase().includes(filter))
            .map(({ name, value }) => {
                const row = newElement('tr', '');
                row.append(newElement('td', '', name), newElement('td', '', value));

                return row;
            });

        getElement('property-rows').replaceChildren(...rows);
    }

    /** Shows the results of the locator test and of the last member call. */
    showResults() {
        const { invokeResult, testResult } = this.inspector.state;

        getElement('member-result').value = invokeResult;
        getElement('test-result').textContent = testResult;
    }

    /** Shows another control. */
    showSelection() {
        const { header, selectedId, snapshot } = this.inspector.state;

        // Offer only the actions that this type of control understands.
        const buttons = (snapshot?.actions ?? []).map((action) => {
            const button = newElement('button', 'button', action.label);
            button.type = 'button';
            button.dataset.testId = `quick-action-${action.id}-button`;
            button.addEventListener('click', () => this.inspector.invokeAction(action, this.actionText.value));

            return button;
        });

        // Show the control in all parts of the panel together, so they never describe two different ones.
        getElement('details-header').textContent = header;
        getElement('details-id').textContent = selectedId;
        getElement('action-list').replaceChildren(...buttons);
        this.showProperties();
        this.updateCommands();
    }

    /** Runs the commands of the buttons and keeps the buttons up to date while the user types. */
    connectCommands() {
        const { inspector } = this;
        const getValue = (id) => getElement(id).value;
        const commands = {
            'clear-matches': () => inspector.clearMatches(),
            'copy-id': () => inspector.copyText(inspector.state.selectedId),
            'invoke-member': () => inspector.invokeMember(
                getValue('member-kind'),
                getValue('member-name'),
                getValue('member-arguments')
            ),
            'invoke-menu': () => inspector.invokeMenu(getValue('menu-path')),
            'maximize-window': () => inspector.setWindowMaximized(),
            'send-key': () => inspector.sendKey(KEYS.find(({ name }) => name === getValue('key'))),
            'switch-window': () => inspector.switchWindow()
        };

        for (const [id, command] of Object.entries(commands)) {
            getElement(id).addEventListener('click', command);
        }

        for (const id of ['member-name', 'menu-path', 'test-value']) {
            getElement(id).addEventListener('input', () => this.updateCommands());
        }

        // The form also runs the test when the user presses Enter in the field.
        getElement('locator-form').addEventListener('submit', (event) => {
            event.preventDefault();

            if (!getElement('find-locator').disabled) {
                inspector.testLocator(getValue('test-strategy'), getValue('test-value').trim());
            }
        });

        this.filter.addEventListener('input', () => this.showProperties());
        this.showAll.addEventListener('change', () => this.showProperties());
    }

    /** Creates the card of one locator. */
    newLocatorCard(locator) {
        const card = newElement('article', 'locator-card');
        const body = newElement('div', 'locator-card__body');
        const heading = newElement('p', 'locator-card__heading');

        // Mark a unique locator, because only that one finds the right control for certain.
        const countClass = locator.isUnique
            ? 'locator-card__count locator-card__count--unique'
            : 'locator-card__count';
        const countText = locator.isUnique
            ? 'Unique'
            : `${locator.matchCount} matches`;
        const copy = newElement('button', 'button button--icon');

        // The button shows only a picture, so it needs a text for screen readers.
        copy.type = 'button';
        copy.title = 'Copy the locator';
        copy.setAttribute('aria-label', 'Copy locator');
        copy.append(newIcon('copy'));
        copy.addEventListener('click', () => this.inspector.copyText(locator.value));

        // Put the card together: the strategy and the count above the locator, and the button beside them.
        heading.append(newElement('span', '', locator.strategy), newElement('span', countClass, countText));
        body.append(heading, newElement('code', 'locator-card__value', locator.value));
        card.append(body, copy);

        return card;
    }

    /** Switches off the commands that have nothing to work on. */
    updateCommands() {
        const { inspector } = this;
        const isEmpty = (id) => getElement(id).value.trim() === '';

        getElement('copy-id').disabled = inspector.state.selectedId === '';
        getElement('find-locator').disabled = inspector.source === null || isEmpty('test-value');
        getElement('invoke-member').disabled = !inspector.isWindowSelected || isEmpty('member-name');
        getElement('send-key').disabled = !inspector.isControlSelected;

        for (const id of WINDOW_BUTTONS) {
            getElement(id).disabled = !inspector.isWindowSelected;
        }

        getElement('invoke-menu').disabled ||= isEmpty('menu-path');
    }
}
