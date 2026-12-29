// The keys that the driver sends to a control, by the code that WebDriver gives them.
export const KEYS = [
    { name: 'Enter', text: '\uE007' },
    { name: 'Tab', text: '\uE004' },
    { name: 'Escape', text: '\uE00C' },
    { name: 'Space', text: ' ' },
    { name: 'Backspace', text: '\uE003' },
    { name: 'Delete', text: '\uE017' },
    { name: 'Up', text: '\uE013' },
    { name: 'Down', text: '\uE015' },
    { name: 'Left', text: '\uE012' },
    { name: 'Right', text: '\uE014' },
    { name: 'Home', text: '\uE011' },
    { name: 'End', text: '\uE010' },
    { name: 'Page Up', text: '\uE00E' },
    { name: 'Page Down', text: '\uE00F' },
    { name: 'F1', text: '\uE031' },
    { name: 'F2', text: '\uE032' },
    { name: 'F3', text: '\uE033' },
    { name: 'F4', text: '\uE034' },
    { name: 'F5', text: '\uE035' },
    { name: 'F6', text: '\uE036' },
    { name: 'F7', text: '\uE037' },
    { name: 'F8', text: '\uE038' },
    { name: 'F9', text: '\uE039' },
    { name: 'F10', text: '\uE03A' },
    { name: 'F11', text: '\uE03B' },
    { name: 'F12', text: '\uE03C' }
];

// The controls whose entries are found by text.
const ITEM_TYPES = new Set(['JComboBox', 'JList', 'JTabbedPane']);

/**
 * Lists what the driver can do with a control.
 *
 * @param {object} options - The control.
 * @param {string} options.type - The type of the control.
 * @param {boolean} options.isEditable - Whether the control takes text.
 * @param {boolean} options.isWindow - Whether it is a window or the application, which have no own action.
 * @returns {{id: string, label: string}[]} The actions in the order of the buttons.
 */
export function getActions(options) {
    const { type, isEditable, isWindow } = options;

    if (isWindow) {
        return [];
    }

    const actions = [{ id: 'click', label: 'Click' }];

    if (isEditable) {
        actions.push({ id: 'sendText', label: 'Type text' }, { id: 'clear', label: 'Clear' });
    }

    if (ITEM_TYPES.has(type)) {
        actions.push({ id: 'selectItem', label: 'Select entry' });
    }

    if (type === 'Node') {
        actions.push({ id: 'expand', label: 'Expand' }, { id: 'collapse', label: 'Collapse' });
    }

    if (type === 'JInternalFrame') {
        actions.push(
            { id: 'activate', label: 'Bring to front' },
            { id: 'maximize', label: 'Maximize' },
            { id: 'restore', label: 'Restore' },
            { id: 'close', label: 'Close' }
        );
    }

    return actions;
}
