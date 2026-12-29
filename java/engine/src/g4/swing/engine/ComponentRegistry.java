package g4.swing.engine;

import java.awt.Component;
import java.lang.ref.ReferenceQueue;
import java.lang.ref.WeakReference;
import java.util.HashMap;
import java.util.Map;

/**
 * Gives every control one reference for its lifetime, without keeping the control alive.
 *
 * <p>Controls are compared by identity, because an application can override {@code equals}. A reference is never used
 * twice, so an old one cannot point to a new control.</p>
 */
final class ComponentRegistry {
    private final Map<String, Key> byReference = new HashMap<>();
    private final Map<Key, String> byComponent = new HashMap<>();
    private final ReferenceQueue<Component> collected = new ReferenceQueue<>();
    private long next = 1;

    /**
     * Returns the control, or fails when it is gone or no longer on the screen. A reference to an item gives the
     * control that paints it.
     */
    synchronized Component resolve(String reference) {
        int end = reference.indexOf(Items.SEPARATOR);
        Key key = byReference.get(end < 0 ? reference : reference.substring(0, end));
        Component component = key == null ? null : key.get();

        if (component == null || !ComponentTree.isPresent(component)) {
            throw new EngineException(EngineException.STALE,
                "The control '" + reference + "' is no longer on the screen.");
        }

        return component;
    }

    // Gives the same control the same reference for as long as it lives.
    synchronized String getReference(Component component) {
        removeCollected();
        Key key = new Key(component, collected);
        String reference = byComponent.get(key);

        if (reference == null) {
            reference = "c" + next++;
            byComponent.put(key, reference);
            byReference.put(reference, key);
        }

        return reference;
    }

    // Forgets the controls that Java has released, so the table does not grow for ever.
    private void removeCollected() {
        for (Object key = collected.poll(); key != null; key = collected.poll()) {
            // A key that only served a lookup is queued too; it equals no stored key once its control is gone.
            String reference = byComponent.remove(key);

            if (reference != null) {
                byReference.remove(reference);
            }
        }
    }

    private static final class Key extends WeakReference<Component> {
        private final int hash;

        Key(Component component, ReferenceQueue<Component> queue) {
            super(component, queue);
            hash = System.identityHashCode(component);
        }

        @Override
        public boolean equals(Object other) {
            if (this == other) {
                return true;
            }

            Component component = get();

            return other instanceof Key && component != null && component == ((Key) other).get();
        }

        @Override
        public int hashCode() {
            return hash;
        }
    }
}
