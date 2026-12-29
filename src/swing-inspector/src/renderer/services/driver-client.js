// The address of a driver that was started with its default settings.
export const DEFAULT_DRIVER_URL = 'http://localhost:5557/wd/hub';

// The member that marks an object as an element for every W3C client.
const ELEMENT_KEY = 'element-6066-11e4-a52e-4f735466cecf';

// The names of this computer in an address. Only then the desktop of the application is this one.
const LOCAL_HOSTS = new Set(['localhost', '127.0.0.1', '[::1]']);

/**
 * Reports an error of the driver with its W3C code and its Swing kind.
 */
export class DriverError extends Error {
    /**
     * Creates the error.
     *
     * @param {string} code - The W3C error code.
     * @param {string|null} kind - The kind that Swing problems have, such as applicationClosed.
     * @param {string} message - The explanation.
     */
    constructor(code, kind, message) {
        super(message);
        this.name = 'DriverError';
        this.code = code;
        this.kind = kind;
    }
}

/**
 * Talks to one session of a Swing driver over its REST routes.
 *
 * @remarks
 * The client gets its transport from outside: the window uses the main process, because a page may not
 * call any address, and the tests use a stand-in.
 */
export class DriverClient {
    /**
     * Creates a client without a session.
     *
     * @param {string} driverUrl - The address of the driver.
     * @param {Function} sendRequest - Sends `{ method, url, body }` and resolves to `{ status, text }`,
     * or to `{ failure }` when nothing answered.
     * @throws {Error} The address is no HTTP address.
     */
    constructor(driverUrl, sendRequest) {
        this.address = getAddress(driverUrl);
        this.baseUrl = this.address.href.replace(/\/{0,10}$/, '');
        this.sendRequest = sendRequest;
        this.sessionId = '';
        this.processId = 0;
        this.isOwner = false;
    }

    /** Tells whether the driver runs on this computer, so its screen is the one the user sees. */
    get isLocal() {
        return LOCAL_HOSTS.has(this.address.hostname);
    }

    /** Joins a session that another program created. That program also ends it. */
    async connectSession(sessionId) {
        const value = await this.send('GET', `/session/${encodeURIComponent(sessionId)}`);
        this.setSession(value, false);
    }

    /** Reads an attribute of a control as text, or null when the control does not have it. */
    async getAttribute(element, name) {
        const value = await this.sendSession('GET', `/element/${element}/attribute/${encodeURIComponent(name)}`);

        return typeof value === 'string'
            ? value
            : null;
    }

    /** Finds the control under the mouse on the computer of the driver, or null when there is none. */
    async findElementAtPointer() {
        return this.findOptional('GET', '/swing/element/pointer');
    }

    /** Finds the control at a place of the screen, or null when there is none. */
    async findElementAt(point) {
        return this.findOptional('POST', '/swing/element/at', point);
    }

    /** Finds every control that matches a locator. */
    async findElements(strategy, value) {
        const elements = await this.sendSession('POST', '/elements', { using: strategy, value });

        return elements.map((element) => element[ELEMENT_KEY]);
    }

    /** Finds an entry of a list, a combo box or the tabs by its text. */
    async findItem(element, text) {
        const item = await this.sendSession('POST', `/swing/element/${element}/item`, { text });

        return item[ELEMENT_KEY];
    }

    /** Lists the applications that the driver can attach to. */
    getApplications() {
        return this.send('GET', '/swing/applications');
    }

    /** Reads the page source as XML. */
    getPageSource() {
        return this.sendSession('GET', '/source');
    }

    /** Reads the place and size of the screens, the main one first. */
    getScreens() {
        return this.sendSession('GET', '/swing/screens');
    }

    /** Takes a screenshot of the current window as a Base64 PNG. */
    getScreenshot() {
        return this.sendSession('GET', '/screenshot');
    }

    /** Lists the open sessions of the driver. */
    async getSessions() {
        const status = await this.send('GET', '/status');

        return status?.sessions ?? [];
    }

    /** Reads the handle of the current window. */
    getWindow() {
        return this.sendSession('GET', '/window');
    }

    /** Runs a standard command on a control, such as click or value. */
    invokeElement(element, command, body = {}) {
        return this.sendSession('POST', `/element/${element}/${command}`, body);
    }

    /** Chooses an item of the menu bar of the current window. */
    invokeMenu(path) {
        return this.sendSession('POST', '/swing/menu', { path });
    }

    /** Runs a Swing command on a control, such as expand or call. */
    invokeSwing(element, command, body = {}) {
        return this.sendSession('POST', `/swing/element/${element}/${command}`, body);
    }

    /** Creates a session. This client ends it. */
    async newSession(capabilities) {
        const body = { capabilities: { alwaysMatch: capabilities } };
        this.setSession(await this.send('POST', '/session', body), true);
    }

    /** Ends the session if this client created it. A joined session stays open. */
    async removeSession() {
        const isNothingToEnd = !this.isOwner || this.sessionId === '';

        if (isNothingToEnd) {
            return;
        }

        // Forget the session first, so a second call does not end it twice.
        const path = `/session/${this.sessionId}`;
        this.sessionId = '';
        await this.send('DELETE', path);
    }

    /** Maximizes the current window. */
    setMaximized() {
        return this.sendSession('POST', '/window/maximize', {});
    }

    /** Makes a window the current one and brings it to the front. */
    switchWindow(handle) {
        return this.sendSession('POST', '/window', { handle });
    }

    /**
     * Sends a request that finds one control.
     *
     * @param {string} method - The HTTP method.
     * @param {string} path - The route below the session.
     * @param {object} [body] - The body.
     * @returns {Promise<string|null>} The reference, or null when there is no control.
     */
    async findOptional(method, path, body) {
        try {
            const element = await this.sendSession(method, path, body);

            return element[ELEMENT_KEY];
        } catch (error) {
            // An empty place is an answer and no failure, because the mouse is mostly somewhere else.
            const isEmptyPlace = error instanceof DriverError && error.code === 'no such element';

            if (isEmptyPlace) {
                return null;
            }

            throw error;
        }
    }

    /**
     * Sends a request to the driver.
     *
     * @param {string} method - The HTTP method.
     * @param {string} path - The route.
     * @param {object} [body] - The body.
     * @returns {Promise<any>} The value of the answer.
     * @throws {DriverError} The driver refused, or did not answer.
     */
    async send(method, path, body) {
        let status;
        let answer;

        // A stopped driver and another program behind the address both end here, so name the address.
        try {
            const response = await this.sendRequest({ method, url: this.baseUrl + path, body });

            if (response.failure) {
                throw new Error(response.failure);
            }

            status = response.status;
            answer = JSON.parse(response.text);
        } catch (error) {
            throw new DriverError(
                'unknown error',
                null,
                `The driver at ${this.baseUrl} did not answer. ${error.message}`
            );
        }

        if (status < 400) {
            return answer?.value ?? null;
        }

        // Another program can answer with any shape, so every part has a fallback.
        const value = answer?.value ?? {};

        throw new DriverError(
            value.error ?? 'unknown error',
            value.data?.swingErrorKind ?? null,
            value.message ?? `The driver answered with HTTP status ${status}.`
        );
    }

    /** Sends a request within the session. */
    sendSession(method, path, body) {
        return this.send(method, `/session/${this.sessionId}${path}`, body);
    }

    /** Keeps the session and the process, which both answers of the driver describe the same way. */
    setSession(value, isOwner) {
        this.sessionId = value.sessionId;
        this.isOwner = isOwner;
        this.processId = value.capabilities?.['swing:application']?.processId ?? 0;
    }
}

/**
 * Requires an HTTP address.
 *
 * @param {string} driverUrl - The text of the user.
 * @returns {URL} The address.
 * @throws {Error} The text is no HTTP address.
 */
function getAddress(driverUrl) {
    const text = driverUrl.trim();
    const isHttp = /^https?:\/\//i.test(text);
    const isInvalid = !isHttp || !URL.canParse(text);

    if (isInvalid) {
        throw new Error(`'${text}' is not an HTTP address, such as ${DEFAULT_DRIVER_URL}.`);
    }

    return new URL(text);
}
