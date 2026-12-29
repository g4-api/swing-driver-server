import { newElement } from './elements.js';
import { newIcon } from './icons.js';

import { newSummary } from '../services/inspector-source.js';

import {
    ROOT_ID,
    getId
} from '../services/page-source.js';

/**
 * Shows the controls of the application as a tree.
 *
 * @remarks
 * Only the open branches become elements of the page. The component keeps the open branches by their path, so
 * they stay open when the application is read again.
 */
export class ElementTree {
    /**
     * Creates the tree.
     *
     * @param {HTMLElement} host - The element that holds the rows.
     * @param {Function} onSelected - Receives the path of the control that the user chose.
     */
    constructor(host, onSelected) {
        this.host = host;
        this.onSelected = onSelected;
        this.expandedIds = new Set([ROOT_ID]);
        this.root = null;
        this.selectedId = '';
        this.host.addEventListener('click', (event) => this.onClick(event));
        this.host.addEventListener('keydown', (event) => this.onKeyDown(event));
    }

    /** Shows a new reading of the application. */
    setRoot(root) {
        // Another selection does not change the reading, and drawing thousands of rows takes time.
        if (root === this.root) {
            return;
        }

        this.root = root;
        this.show();
    }

    /**
     * Marks a control and opens the branches above it.
     *
     * @param {string} id - The path of the control, or an empty text for none.
     * @param {string[]} ancestorIds - The paths from the application down to the control.
     * @returns {void}
     */
    setSelection(id, ancestorIds) {
        const isHidden = ancestorIds.some((ancestorId) => !this.expandedIds.has(ancestorId));
        this.selectedId = id;

        if (isHidden) {
            ancestorIds.forEach((ancestorId) => this.expandedIds.add(ancestorId));
            this.show();
        }

        this.showSelection();
        this.getSelectedRow()?.scrollIntoView({ block: 'nearest' });
    }

    /** Collects the rows of all open branches from top to bottom. */
    getRows() {
        const rows = [];

        const addRows = (node, level) => {
            const id = getId(node);
            const isExpanded = this.expandedIds.has(id);
            rows.push({ isExpanded, level, node });

            if (isExpanded) {
                node.children.forEach((child) => addRows(child, level + 1));
            }
        };

        if (this.root !== null) {
            addRows(this.root, 0);
        }

        return rows;
    }

    /** Finds the row of the selection, or undefined when its branch is closed. */
    getSelectedRow() {
        return [...this.host.children].find((row) => row.dataset.id === this.selectedId);
    }

    /** Creates the row of one control. */
    newRow({ isExpanded, level, node }) {
        const summary = newSummary(node);
        const row = newElement('div', 'element-tree__row');
        const toggle = newElement('span', 'element-tree__toggle');

        // Tell the level and the role, which the indentation and screen readers use.
        row.dataset.id = summary.id;
        row.style.setProperty('--element-tree-level', `${level}`);
        row.setAttribute('aria-level', `${level + 1}`);
        row.setAttribute('role', 'treeitem');

        // Only a control with children gets an arrow, so the user sees where the tree goes on.
        if (summary.isContainer) {
            row.setAttribute('aria-expanded', `${isExpanded}`);
            toggle.classList.toggle('element-tree__toggle--expanded', isExpanded);
            toggle.append(newIcon('play'));
        }

        // Show the type first, because it is the only text that every control has.
        row.append(toggle, newElement('span', 'element-tree__type', summary.type));

        if (summary.name !== '') {
            row.append(newElement('span', 'element-tree__name', summary.name));
        }

        if (summary.text !== '') {
            row.append(newElement('span', 'element-tree__text', `“${summary.text}”`));
        }

        return row;
    }

    /** Opens or closes a branch, or selects the control of the row. */
    onClick(event) {
        const row = event.target.closest('.element-tree__row');

        if (row === null) {
            return;
        }

        const isToggle = event.target.closest('.element-tree__toggle') !== null && row.hasAttribute('aria-expanded');

        if (isToggle) {
            this.setExpanded(row.dataset.id, !this.expandedIds.has(row.dataset.id));
            return;
        }

        this.onSelected(row.dataset.id);
    }

    /** Moves the selection with the keys that every tree uses. */
    onKeyDown(event) {
        // Start at the first row when nothing is selected, and ignore the keys in an empty tree.
        const row = this.getSelectedRow() ?? this.host.firstElementChild;

        if (row === null) {
            return;
        }

        // Left closes a branch or goes to its parent, and right opens it, as in the file explorer.
        const id = row.dataset.id;
        const isExpanded = row.getAttribute('aria-expanded') === 'true';
        const isClosed = row.getAttribute('aria-expanded') === 'false';
        const commands = {
            ArrowDown: () => row.nextElementSibling && this.onSelected(row.nextElementSibling.dataset.id),
            ArrowLeft: () => isExpanded
                ? this.setExpanded(id, false)
                : this.selectParent(row),
            ArrowRight: () => isClosed && this.setExpanded(id, true),
            ArrowUp: () => row.previousElementSibling && this.onSelected(row.previousElementSibling.dataset.id)
        };

        // Leave every other key to the page.
        const command = commands[event.key];

        if (command === undefined) {
            return;
        }

        // The keys would also scroll the tree.
        event.preventDefault();
        command();
    }

    /** Selects the row that is one level higher. */
    selectParent(row) {
        const level = Number(row.getAttribute('aria-level'));
        let parent = row.previousElementSibling;

        // The rows are flat, so the parent is the nearest row above with a lower level.
        const testBeside = (other) => other !== null && Number(other.getAttribute('aria-level')) >= level;

        while (testBeside(parent)) {
            parent = parent.previousElementSibling;
        }

        if (parent !== null) {
            this.onSelected(parent.dataset.id);
        }
    }

    /** Opens or closes a branch. */
    setExpanded(id, isExpanded) {
        if (isExpanded) {
            this.expandedIds.add(id);
        } else {
            this.expandedIds.delete(id);
        }

        this.show();
    }

    /** Draws all rows. The place of the scroll bar stays, because the browser keeps it for the same host. */
    show() {
        this.host.replaceChildren(...this.getRows().map((row) => this.newRow(row)));
        this.showSelection();
    }

    /** Marks the row of the selection. */
    showSelection() {
        for (const row of this.host.children) {
            row.setAttribute('aria-selected', `${row.dataset.id === this.selectedId}`);
        }
    }
}
