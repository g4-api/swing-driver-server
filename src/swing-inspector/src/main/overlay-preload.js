const {
    contextBridge,
    ipcRenderer
} = require('electron');

// The page of the overlay only receives frames. It can ask for nothing.
contextBridge.exposeInMainWorld('overlay', {
    onFrames: (callback) => ipcRenderer.on('overlay:frames', (_event, frames) => callback(frames))
});
