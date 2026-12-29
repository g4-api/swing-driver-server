const {
    contextBridge,
    ipcRenderer
} = require('electron');

/**
 * Subscribes the page to a message of the main process.
 *
 * @param {string} channel - The channel.
 * @returns {Function} Takes the callback of the page and hides the event object from it.
 */
function newSubscription(channel) {
    return (callback) => ipcRenderer.on(channel, (_event, value) => callback(value));
}

// The only way from the page to the computer. Every entry is one narrow command, so the page itself can read no
// file and start no program.
contextBridge.exposeInMainWorld('inspector', {
    // Answers the request of the main process to end the sessions before the window closes.
    completeClose: () => ipcRenderer.send('inspector:closed'),

    // Copies a text.
    copyText: (text) => ipcRenderer.invoke('inspector:copyText', text),

    // Reads the place of the mouse on the desktop.
    getCursor: () => ipcRenderer.invoke('inspector:getCursor'),

    // Receives the request to end the sessions.
    onClosing: newSubscription('inspector:closing'),

    // Receives a shortcut that was pressed while another program had the focus.
    onShortcut: newSubscription('inspector:shortcut'),

    // Reads the saved settings of driver sessions.
    readCapabilitySets: () => ipcRenderer.invoke('inspector:readCapabilitySets'),

    // Saves them all.
    saveCapabilitySets: (sets) => ipcRenderer.invoke('inspector:saveCapabilitySets', sets),

    // Sends an HTTP request to a driver.
    sendRequest: (request) => ipcRenderer.invoke('inspector:sendRequest', request),

    // Shows frames on the desktop. An empty list removes them.
    showFrames: (frames, screens) => ipcRenderer.invoke('inspector:showFrames', frames, screens),

    // Starts the driver for the applications of this computer and returns its address.
    startDriver: () => ipcRenderer.invoke('inspector:startDriver')
});
