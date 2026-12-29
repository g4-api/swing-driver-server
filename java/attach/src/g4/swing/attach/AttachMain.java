package g4.swing.attach;

import com.sun.tools.attach.VirtualMachine;
import com.sun.tools.attach.VirtualMachineDescriptor;
import java.nio.charset.StandardCharsets;
import java.util.Base64;

/**
 * Helper process that loads the agent into a running JVM, or lists the JVMs of the current user.
 *
 * <p>The attach interface belongs to the JDK, and the bitness of this process must match the target, so the driver
 * cannot do this itself.</p>
 */
public final class AttachMain {
    // Holds only static members, so nobody creates one.
    private AttachMain() {
    }

    /**
     * @param arguments {@code list}, or {@code attach <processId> <agentJar> <connectionFile>}
     */
    public static void main(String[] arguments) {
        try {
            if (arguments.length == 1 && arguments[0].equals("list")) {
                writeList();

                return;
            }

            if (arguments.length == 4 && arguments[0].equals("attach")) {
                VirtualMachine machine = VirtualMachine.attach(arguments[1]);

                try {
                    machine.loadAgent(arguments[2], arguments[3]);
                } finally {
                    machine.detach();
                }

                return;
            }

            fail("usage: list | attach <processId> <agentJar> <connectionFile>");
        } catch (Exception e) {
            // The exit code is only a hint for the driver: a new JDK reports an error for Java 8 although the agent
            // was loaded, so the driver trusts the connection of the agent.
            fail(e.toString());
        }
    }

    /**
     * Writes one line per JVM except this one: the process and its main class or jar with arguments, in Base64 for
     * any alphabet.
     */
    private static void writeList() {
        for (VirtualMachineDescriptor machine : VirtualMachine.list()) {
            if (machine.displayName().startsWith(AttachMain.class.getName())) {
                continue;
            }

            byte[] name = machine.displayName().getBytes(StandardCharsets.UTF_8);
            System.out.println(machine.id() + "\t" + Base64.getEncoder().encodeToString(name));
        }
    }

    // Ends with an exit code that is not zero, which is how the driver sees the failure.
    private static void fail(String message) {
        System.err.println(message);
        System.exit(1);
    }
}
