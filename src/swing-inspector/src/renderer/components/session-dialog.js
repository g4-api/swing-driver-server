import {
    getElement,
    setOptions
} from './elements.js';

import { connectTabs } from './tabs.js';

import {
    formatCapabilities,
    getFormFields,
    newCapabilities,
    readCapabilities
} from '../services/capabilities-form.js';

import {
    findCapabilitySet,
    getCapabilitiesText,
    removeCapabilitySet,
    renameCapabilitySet,
    setCapabilitySet
} from '../services/capability-sets.js';

import {
    DEFAULT_DRIVER_URL,
    DriverClient
} from '../services/driver-client.js';

import { getApplicationText } from '../services/inspector.js';

// The fields of the form that write into the capabilities.
const FORM_FIELDS = [
    'app',
    'arguments',
    'javaArguments',
    'javaPath',
    'mainClass',
    'processId',
    'windowTitle',
    'workingDirectory'
];

// The panel with the sessions that another program opened.
const OPEN_SESSION_PANEL = 'open-session-panel';

/**
 * Creates a session of a driver, or joins one that is already open.
 *
 * @remarks
 * The form and the JSON show the same capabilities. A change on one side is written to the other one, and the
 * JSON keeps everything that the form does not know.
 */
export class SessionDialog {
    /**
     * Connects the dialog.
     *
     * @param {object} bridge - The commands of the main process.
     * @param {object} inspector - The inspector that shows the new session.
     */
    constructor(bridge, inspector) {
        this.bridge = bridge;
        this.inspector = inspector;
        this.capabilities = getElement('capabilities');
        this.dialog = getElement('session-dialog');
        this.isBusy = false;
        this.isJoining = false;
        this.sets = [];

        // Start with the address of a driver on this computer, which most users have.
        connectTabs(this.dialog.querySelector('[role="tablist"]'), (panelId) => this.onTabSelected(panelId));
        getElement('driver-url').value = DEFAULT_DRIVER_URL;
        getElement('open-driver-url').value = DEFAULT_DRIVER_URL;
        this.capabilities.value = '{}';
        this.connectForm();
        this.connectCommands();
        setOptions(getElement('open-session-id'), [], 'No open sessions on this driver');
    }

    /** Shows the dialog with the applications and the saved sets of this moment. */
    async open() {
        const { applications } = this.inspector.state;
        const items = applications.map((application) => ({
            text: getApplicationText(application),
            value: `${application.processId}`
        }));

        // Open at once and read the saved sets afterwards, so a slow disk does not delay the dialog.
        setOptions(getElement('fill-application'), items, 'No Swing application on this computer');
        this.showStatus('');
        this.dialog.showModal();
        this.sets = await this.bridge.readCapabilitySets();
        this.showSets('');
        this.updateCommands();
    }

    /** Runs the commands of the buttons. */
    connectCommands() {
        const commands = {
            'cancel-session': () => this.dialog.close(),
            'delete-set': () => this.removeSet(),
            'fill-form': () => this.setProcess(getElement('fill-application').value),
            'format-json': () => {
                this.capabilities.value = formatCapabilities(readCapabilities(this.capabilities.value));
            },
            'refresh-sessions': () => this.updateSessions(),
            'rename-set': () => this.renameSet(),
            'save-set': () => this.saveSet(),
            'submit-session': () => this.connectSession()
        };

        for (const [id, command] of Object.entries(commands)) {
            getElement(id).addEventListener('click', () => this.invokeCommand(command));
        }

        getElement('open-session-id').addEventListener('change', () => this.updateCommands());
        getElement('set-name').addEventListener('input', () => this.updateCommands());
        getElement('saved-set').addEventListener('change', (event) => this.selectSet(event.target.value));
    }

    /** Keeps the form and the JSON equal. */
    connectForm() {
        const onFormInput = () => {
            const fields = Object.fromEntries(FORM_FIELDS.map((name) => [name, getElement(`form-${name}`).value]));

            // The JSON was not valid when the user started, so the form replaces it.
            const present = this.testCapabilities()
                ? readCapabilities(this.capabilities.value)
                : {};
            this.capabilities.value = formatCapabilities(newCapabilities(present, fields));
            this.updateCommands();
        };

        for (const name of FORM_FIELDS) {
            getElement(`form-${name}`).addEventListener('input', onFormInput);
        }

        this.capabilities.addEventListener('input', () => this.updateForm());
    }

    /** Creates or joins the session and hands it to the inspector. */
    async connectSession() {
        const urlField = this.isJoining
            ? 'open-driver-url'
            : 'driver-url';

        // Join or create the session before the dialog closes, so a failure keeps the input.
        const client = new DriverClient(getElement(urlField).value, this.bridge.sendRequest);

        if (this.isJoining) {
            this.showStatus('Joining the session…');
            await client.connectSession(getElement('open-session-id').value);
        } else {
            this.showStatus('Creating the session…');
            await client.newSession(readCapabilities(this.capabilities.value));
        }

        this.dialog.close();

        // The inspector reports its own failures, so the dialog does not wait for the first reading.
        this.inspector.connect(client);
    }

    /** Runs a command, blocks the buttons meanwhile, and shows a failure. */
    async invokeCommand(command) {
        // Block the buttons, so a second click cannot start a second session.
        this.isBusy = true;
        this.updateCommands();

        // Show the reason in the dialog, where the user can correct the input.
        try {
            await command();
        } catch (error) {
            this.showStatus(error.message);
        } finally {
            this.isBusy = false;
            this.updateCommands();
        }
    }

    /** Changes the buttons for the opened tab. */
    onTabSelected(panelId) {
        this.isJoining = panelId === OPEN_SESSION_PANEL;
        getElement('submit-session').textContent = this.isJoining
            ? 'Attach'
            : 'Create session';
        this.updateCommands();

        if (this.isJoining) {
            this.invokeCommand(() => this.updateSessions());
        }
    }

    /** Deletes the chosen set. */
    async removeSet() {
        const sets = removeCapabilitySet(this.sets, getElement('saved-set').value);
        await this.saveSets(sets, '', 'The set is deleted.');
    }

    /** Gives the chosen set the name of the field. */
    async renameSet() {
        const name = getElement('set-name').value.trim();
        const sets = renameCapabilitySet(this.sets, getElement('saved-set').value, name);
        await this.saveSets(sets, name, `The set is now '${name}'.`);
    }

    /** Saves the address and the capabilities under the name of the field. */
    async saveSet() {
        const name = getElement('set-name').value.trim();
        const sets = setCapabilitySet(this.sets, {
            capabilities: this.capabilities.value,
            driverUrl: getElement('driver-url').value,
            name
        });
        await this.saveSets(sets, name, `The set '${name}' is saved.`);
    }

    /** Writes the sets and shows them. The list changes only after the file was written. */
    async saveSets(sets, name, message) {
        await this.bridge.saveCapabilitySets(sets);
        this.sets = sets;
        this.showSets(name);
        this.showStatus(message);
    }

    /** Loads a saved set into the dialog. */
    selectSet(name) {
        const set = findCapabilitySet(this.sets, name);

        if (set) {
            getElement('driver-url').value = set.driverUrl;
            getElement('set-name').value = set.name;
            this.capabilities.value = getCapabilitiesText(set);
            this.updateForm();
        }

        this.updateCommands();
    }

    /** Attaches to a process. The other fields would contradict it, so they are emptied. */
    setProcess(processId) {
        for (const name of FORM_FIELDS) {
            getElement(`form-${name}`).value = '';
        }

        const field = getElement('form-processId');
        field.value = processId;
        field.dispatchEvent(new Event('input'));
    }

    /** Fills the list of the saved sets and chooses one. */
    showSets(name) {
        const items = this.sets.map((set) => ({ text: set.name, value: set.name }));
        const hasItems = items.length > 0;
        const entries = hasItems
            ? [{ text: 'Select a saved set', value: '' }, ...items]
            : [];

        setOptions(getElement('saved-set'), entries, 'No saved sets yet');
        getElement('saved-set').value = name;
    }

    /** Shows a text at the bottom of the dialog. */
    showStatus(text) {
        getElement('session-status').textContent = text;
    }

    /** Tests whether the JSON can be read, and says what is wrong with it. */
    testCapabilities() {
        try {
            readCapabilities(this.capabilities.value);
            getElement('capabilities-error').textContent = '';

            return true;
        } catch (error) {
            getElement('capabilities-error').textContent = error.message;

            return false;
        }
    }

    /** Switches off the commands that cannot run now. */
    updateCommands() {
        // Work out first what the fields allow.
        const isValid = this.testCapabilities();
        const isNamed = getElement('set-name').value.trim() !== '';
        const isSetSelected = getElement('saved-set').value !== '';
        const isReady = this.isJoining
            ? getElement('open-session-id').value !== ''
            : isValid;

        // Then block every button that has nothing to work on.
        getElement('delete-set').disabled = !isSetSelected;
        getElement('fill-form').disabled = getElement('fill-application').value === '';
        getElement('format-json').disabled = !isValid;
        getElement('rename-set').disabled = !isSetSelected || !isNamed;
        getElement('save-set').disabled = !isNamed || !isValid;
        getElement('submit-session').disabled = this.isBusy || !isReady;
    }

    /** Copies the JSON into the form. Invalid JSON leaves the form as it is until the user has finished. */
    updateForm() {
        if (this.testCapabilities()) {
            const fields = getFormFields(readCapabilities(this.capabilities.value));

            for (const name of FORM_FIELDS) {
                getElement(`form-${name}`).value = fields[name];
            }
        }

        this.updateCommands();
    }

    /** Reads the open sessions of the driver. */
    async updateSessions() {
        const client = new DriverClient(getElement('open-driver-url').value, this.bridge.sendRequest);
        const sessions = await client.getSessions();
        const items = sessions.map((session) => ({ text: session, value: session }));

        setOptions(getElement('open-session-id'), items, 'No open sessions on this driver');
        this.showStatus(`${sessions.length} open session(s).`);
    }
}
