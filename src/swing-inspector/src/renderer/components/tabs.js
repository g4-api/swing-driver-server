/**
 * Connects a row of tabs with its panels.
 *
 * @remarks
 * The markup names the panel of each tab in `aria-controls`. The arrow keys move between the tabs, as screen
 * readers expect it.
 *
 * @param {HTMLElement} tabList - The row of tabs.
 * @param {Function} [onSelected] - Receives the id of the panel that the user opened.
 * @returns {Function} Opens the panel with an id.
 */
export function connectTabs(tabList, onSelected = () => undefined) {
    const tabs = [...tabList.querySelectorAll('[role="tab"]')];

    const selectTab = (selected) => {
        for (const tab of tabs) {
            const isSelected = tab === selected;
            const panelId = tab.getAttribute('aria-controls');

            tab.setAttribute('aria-selected', `${isSelected}`);
            tab.tabIndex = isSelected ? 0 : -1;
            document.getElementById(panelId).hidden = !isSelected;
        }

        onSelected(selected.getAttribute('aria-controls'));
    };

    const onKeyDown = (event) => {
        const steps = { ArrowLeft: -1, ArrowRight: 1 };
        const step = steps[event.key];

        if (step === undefined) {
            return;
        }

        // Continue at the other end, so the keys never stop.
        const position = (tabs.indexOf(event.target) + step + tabs.length) % tabs.length;
        selectTab(tabs[position]);
        tabs[position].focus();
    };

    for (const tab of tabs) {
        tab.addEventListener('click', () => selectTab(tab));
        tab.addEventListener('keydown', onKeyDown);
    }

    return (panelId) => selectTab(tabs.find((tab) => tab.getAttribute('aria-controls') === panelId));
}
