package g4.swing.engine;

import java.awt.event.MouseEvent;
import org.netbeans.jemmy.drivers.input.MouseEventDriver;
import org.netbeans.jemmy.operators.ComponentOperator;
import org.netbeans.jemmy.operators.Operator;

/**
 * The mouse driver of Jemmy without its trace, which prints a stack trace to the console of the application for every
 * move. It sends events to the queue of the application and never moves the real mouse.
 *
 * <p>The trace is a static method, so every method that calls it is replaced by the same event without the call.</p>
 */
final class SilentMouseDriver extends MouseEventDriver {
    @Override
    public void pressMouse(ComponentOperator operator, int x, int y, int button, int modifiers) {
        dispatchEvent(operator.getSource(), MouseEvent.MOUSE_PRESSED, modifiers, x, y, 1, button);
    }

    @Override
    public void releaseMouse(ComponentOperator operator, int x, int y, int button, int modifiers) {
        dispatchEvent(operator.getSource(), MouseEvent.MOUSE_RELEASED, modifiers, x, y, 1, button);
    }

    @Override
    public void moveMouse(ComponentOperator operator, int x, int y) {
        dispatchEvent(operator.getSource(), MouseEvent.MOUSE_MOVED, 0, x, y, 0, Operator.getDefaultMouseButton());
    }

    @Override
    public void dragMouse(ComponentOperator operator, int x, int y, int button, int modifiers) {
        dispatchEvent(operator.getSource(), MouseEvent.MOUSE_DRAGGED, modifiers, x, y, 1, button);
    }

    @Override
    public void enterMouse(ComponentOperator operator) {
        // The original asks the event thread for the size of the control, which waits forever when the thread is busy.
        dispatchEvent(operator.getSource(), MouseEvent.MOUSE_ENTERED, 0, 0, 0, 0, Operator.getDefaultMouseButton());
    }

    @Override
    public void exitMouse(ComponentOperator operator) {
        dispatchEvent(operator.getSource(), MouseEvent.MOUSE_EXITED, 0, -1, -1, 0, Operator.getDefaultMouseButton());
    }
}
