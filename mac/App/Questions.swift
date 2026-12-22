// MagicBridge for Mac - the questions and messages it shows in a window of their own.
import AppKit

extension AppDelegate {
    func ask(_ title: String, _ text: String, _ yes: String, _ no: String) -> Bool {
        makeQuestion(title, text, yes, no).runModal() == .alertFirstButtonReturn
    }

    private func makeQuestion(
        _ title: String,
        _ text: String,
        _ yes: String,
        _ no: String
    ) -> NSAlert {
        NSApp.activate(ignoringOtherApps: true)
        let question = NSAlert()
        question.messageText = title
        question.informativeText = text
        question.addButton(withTitle: yes)
        question.addButton(withTitle: no)

        return question
    }

    // Return answers nothing here and Esc says no: only a deliberate click agrees.
    func askCarefully(
        _ title: String,
        _ text: String,
        _ yes: String,
        _ no: String
    ) -> Bool {
        let question = makeQuestion(title, text, yes, no)
        question.buttons[0].keyEquivalent = ""
        question.buttons[1].keyEquivalent = "\u{1b}"

        return question.runModal() == .alertFirstButtonReturn
    }

    func alert(_ title: String, _ text: String) {
        NSApp.activate(ignoringOtherApps: true)
        let message = NSAlert()
        message.messageText = title
        message.informativeText = text

        message.runModal()
    }
}
