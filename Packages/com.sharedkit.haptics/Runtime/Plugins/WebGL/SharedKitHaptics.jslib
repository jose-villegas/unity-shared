// The browser's vibration: on a phone's browser that has it (not iOS Safari), and only after the player's first tap.
mergeInto(LibraryManager.library, {
    SharedKitHaptics_Supported: function () {
        return typeof navigator !== "undefined" && typeof navigator.vibrate === "function"
            && navigator.maxTouchPoints > 0 ? 1 : 0;
    },

    SharedKitHaptics_Vibrate: function (milliseconds) {
        try {
            navigator.vibrate(milliseconds);
        } catch (e) {
        }
    },
});
