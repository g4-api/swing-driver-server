/**
 * Turns the moves of the mouse into selections, without a queue of old positions.
 *
 * @remarks
 * One search runs at a time. When the mouse moves meanwhile, only the newest position is searched next,
 * so a slow application never lags behind the mouse.
 */
export class LiveInspector {
    /**
     * Creates a live inspection that is running.
     *
     * @param {object} options - The collaborators.
     * @param {Function} options.onHit - Receives a control that differs from the last one.
     * @param {Function} options.onError - Receives the failure of a search.
     */
    constructor(options) {
        this.onHit = options.onHit;
        this.onError = options.onError;
        this.isPaused = false;
        this.reset();
    }

    /** Forgets the last position and control, so the same control is found again. */
    reset() {
        this.currentId = null;
        this.lastKey = null;
        this.pending = null;
        this.isResolving = false;
        this.version = (this.version ?? 0) + 1;
    }

    /**
     * Accepts a new position of the mouse.
     *
     * @param {string} key - Identifies the position, so an unchanged one is not searched again.
     * @param {Function} resolve - Finds the control at the position, or null.
     * @returns {Promise<void>} Completes when no newer position waits.
     */
    async update(key, resolve) {
        const isIgnored = this.isPaused || key === this.lastKey;

        if (isIgnored) {
            return;
        }

        this.lastKey = key;
        this.pending = resolve;

        // The running loop below picks up the newest position itself.
        if (this.isResolving) {
            return;
        }

        const version = this.version;
        this.isResolving = true;

        const testWaiting = () => this.pending !== null && version === this.version;

        while (testWaiting()) {
            const next = this.pending;
            this.pending = null;
            await this.resolveHit(next, version);
        }

        // A reset during the search already started a new state, which this loop must not touch.
        if (version === this.version) {
            this.isResolving = false;
        }
    }

    /**
     * Runs one search and reports a new control. A miss keeps the previous one.
     *
     * @param {Function} resolve - The search.
     * @param {number} version - The state the search belongs to.
     * @returns {Promise<void>} Completes when the result was reported.
     */
    async resolveHit(resolve, version) {
        try {
            const hit = await resolve();
            const isOutdated = this.isPaused || version !== this.version;
            const isUnchanged = isOutdated || hit === null || hit.id === this.currentId;

            if (isUnchanged) {
                return;
            }

            this.currentId = hit.id;
            this.onHit(hit);
        } catch (error) {
            // One failed search does not end the inspection.
            this.onError(error);
        }
    }
}
