// The Mac's connection server against broken and unexpected messages.
import CryptoKit
import Foundation
import Testing
@testable import MagicBridgeCore

// A running server on its own port, and raw connections to it.
final class RawLink {
    let server: LinkServer
    let port = UInt16.random(in: 20000...48000)

    init() {
        server = LinkServer(
            folder: folder("link"),
            name: "x",
            allow: { _, _ in true },
            handle: { _, reply in _ = reply("a") },
        )
    }

    func dial() -> Int32 {
        let connection = socket(AF_INET, SOCK_STREAM, 0)
        var address = sockaddr_in()
        address.sin_family = sa_family_t(AF_INET)
        address.sin_port = port.bigEndian
        address.sin_addr.s_addr = inet_addr("127.0.0.1")
        _ = withUnsafePointer(to: &address) { pointer in
            pointer.withMemoryRebound(to: sockaddr.self, capacity: 1) { socketAddress in
                Darwin.connect(
                    connection,
                    socketAddress,
                    socklen_t(MemoryLayout<sockaddr_in>.size),
                )
            }
        }

        return connection
    }

    // Sends the parts, then reads everything the server answers until it closes.
    func talk(_ parts: [Data]) -> Data {
        let connection = dial()
        defer { close(connection) }

        for part in parts {
            _ = part.withUnsafeBytes { bytes in
                send(connection, bytes.baseAddress, part.count, 0)
            }
        }

        shutdown(connection, SHUT_WR)
        var all = Data()
        var buffer = [UInt8](repeating: 0, count: 65536)
        while true {
            let received = recv(connection, &buffer, buffer.count, 0)
            if received <= 0 { return all }
            all += buffer.prefix(received)
        }
    }
}

func frame(_ message: Data) -> Data {
    withUnsafeBytes(of: UInt32(message.count).bigEndian) { bytes in Data(bytes) } + message
}

func text(_ message: String) -> Data { frame(Data(message.utf8)) }

func base64(_ count: Int) -> String { Data(count: count).base64EncodedString() }

@MainActor
struct LinkServerTests {
    let link = RawLink()

    init() {
        _ = link.server.start(port: link.port)
    }

    @Test func aPortInUseIsRefused() {
        #expect(!link.server.start(port: link.port))
    }

    @Test func pairingCanBeOpened() {
        link.server.pairing = true

        #expect(link.server.pairing)
    }

    @Test func helloIsAnswered() {
        #expect(link.talk([text("MB1 hello")]) == text("MB1 x"))
    }

    @Test func brokenMessagesGetNoAnswer() {
        #expect(link.talk([text("GET / HTTP/1.1")]).isEmpty)
        #expect(link.talk([frame(Data())]).isEmpty)
        #expect(link.talk([Data([0xFF, 0xFF, 0xFF, 0xFF])]).isEmpty)
        #expect(link.talk([Data([0, 0])]).isEmpty)
    }

    @Test func pairingWithABadKeyGetsNoAnswer() {
        link.server.pairing = true

        let short = link.talk([text("MB1 pair\npc\n\(base64(10))\nAQAB\n\(base64(32))")])
        let impossible = link.talk(
            [text("MB1 pair\npc\n\(base64(256))\n\(base64(0))\n\(base64(32))")])

        #expect(short.isEmpty)
        #expect(impossible.isEmpty)
    }

    @Test func aPCThatBreaksItsPromiseIsntPaired() {
        link.server.pairing = true
        var modulus = Data((0..<256).map { _ in UInt8.random(in: 0...255) })
        modulus[0] |= 0x80
        modulus[255] |= 1

        let reply = link.talk([
            text("MB1 pair\npc\n\(modulus.base64EncodedString())\nAQAB\n\(base64(32))"),
            frame(Data(count: 32)),
        ])

        #expect(reply.count > 300)
        #expect(link.server.key == nil)
    }

    @Test func anUnknownPCIsToldSo() {
        #expect(link.talk([text("MB1 open\nabc\n\(base64(32))")]) == text("unknown"))
    }

    @Test func aKnownNameWithTheWrongProofGetsOnlyTheChallenge() throws {
        let key = Data(count: 32)
        try key.write(to: link.server.keyFile)
        let id = SHA256.hash(data: key).prefix(8).map { byte in String(format: "%02x", byte) }
        let open = text("MB1 open\n\(id.joined())\n\(base64(32))")

        #expect(link.talk([open, frame(Data(count: 32))]).count > 80)
    }

    @Test func aFifthStrangerFromOneComputerWaitsUntilOthersLeave() {
        let idle = (0..<4).map { _ in link.dial() }
        Thread.sleep(forTimeInterval: 0.3)
        #expect(link.talk([text("MB1 hello")]).isEmpty)

        for connection in idle {
            close(connection)
        }

        Thread.sleep(forTimeInterval: 0.5)

        #expect(link.talk([text("MB1 hello")]) == text("MB1 x"))
    }
}
