import SwiftUI
import Photos
import AVFoundation
import UIKit

@main
struct DropApp: App {
    var body: some Scene {
        WindowGroup { ReceiverView().preferredColorScheme(.dark) }
    }
}

struct Clip: Decodable, Identifiable {
    let fileName: String
    let downloadUrl: String
    let savedUrl: String
    let bytes: Int64
    var id: String { savedUrl }
    var title: String {
        fileName.replacingOccurrences(of: "_[a-fA-F0-9]{32}\\.mp4$", with: ".mp4", options: .regularExpression)
    }
}

struct Problem: LocalizedError {
    let message: String
    init(_ message: String) { self.message = message }
    var errorDescription: String? { message }
}

final class NoRedirect: NSObject, URLSessionTaskDelegate {
    func urlSession(_ session: URLSession, task: URLSessionTask,
                    willPerformHTTPRedirection response: HTTPURLResponse, newRequest request: URLRequest,
                    completionHandler: @escaping (URLRequest?) -> Void) {
        completionHandler(nil)
    }
}

@MainActor
final class Receiver: ObservableObject {
    @Published var address = UserDefaults.standard.string(forKey: "pc") ?? ""
    @Published var clips: [Clip] = []
    @Published var busy = false
    @Published var automatic = false
    @Published var status = "Mở Kết nối nhanh trên PC và quét QR bằng Camera."
    @Published var error: String?
    @Published var saved = 0
    private let session = URLSession(configuration: .ephemeral, delegate: NoRedirect(), delegateQueue: nil)

    static func verified(_ text: String) -> URL? {
        let raw = text.trimmingCharacters(in: .whitespacesAndNewlines)
        guard let url = URL(string: raw.contains("://") ? raw : "http://" + raw),
              url.scheme == "http", let host = url.host, url.user == nil, url.password == nil,
              url.query == nil, url.fragment == nil, ["", "/"].contains(url.path),
              let port = url.port, (1...65535).contains(port) else { return nil }
        let parts = host.split(separator: ".").compactMap { UInt8($0) }
        guard parts.count == 4, parts.map({ String($0) }).joined(separator: ".") == host,
              parts[0] == 10 || (parts[0] == 172 && (16...31).contains(parts[1])) ||
              (parts[0] == 192 && parts[1] == 168) else { return nil }
        return URL(string: "http://\(host):\(port)")
    }

    private func check(_ response: URLResponse) throws {
        guard let http = response as? HTTPURLResponse else { throw Problem("Phản hồi không hợp lệ.") }
        if http.statusCode == 401 { throw Problem("Bật lại Kết nối nhanh và kiểm tra Wi-Fi.") }
        guard http.statusCode == 200 else { throw Problem("Máy tính trả về HTTP \(http.statusCode).") }
    }

    private func endpoint(_ pc: URL, _ path: String, prefix: String) throws -> URL {
        guard path.hasPrefix(prefix), let url = URL(string: pc.absoluteString + path),
              url.host == pc.host, url.port == pc.port, url.path.hasPrefix(prefix) else {
            throw Problem("Đường dẫn video không hợp lệ.")
        }
        return url
    }

    private func saveToPhotos(_ clip: Clip, from url: URL) async throws {
        let (temporary, response) = try await session.download(from: url)
        try check(response)
        let file = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString + ".mp4")
        try FileManager.default.moveItem(at: temporary, to: file)
        defer { try? FileManager.default.removeItem(at: file) }
        let size = try file.resourceValues(forKeys: [.fileSizeKey]).fileSize ?? 0
        guard size > 0, Int64(size) == clip.bytes, UIVideoAtPathIsCompatibleWithSavedPhotosAlbum(file.path)
        else { throw Problem("Video chưa đủ dữ liệu hoặc không tương thích với Ảnh.") }
        try await PHPhotoLibrary.shared().performChanges {
            let creation = PHAssetCreationRequest.forAsset()
            creation.addResource(with: .video, fileURL: file, options: nil)
        }
    }

    func sync(receive: Bool, foregroundOnly: Bool = false) async {
        guard !busy else { return }
        guard let pc = Self.verified(address) else {
            error = "Nhập IP nội bộ kèm cổng, ví dụ 192.168.1.147:5050."
            automatic = false
            return
        }
        busy = true
        error = nil
        defer { busy = false }
        do {
            let (data, response) = try await session.data(from: pc.appendingPathComponent("api/list"))
            try check(response)
            let batch = try JSONDecoder().decode([Clip].self, from: data)
            UserDefaults.standard.set(pc.absoluteString, forKey: "pc")
            clips = batch
            status = batch.isEmpty ? "Đã kết nối · Đang chờ video" : "\(batch.count) video sẵn sàng"
            guard receive, !batch.isEmpty else { return }
            let permission = await PHPhotoLibrary.requestAuthorization(for: .addOnly)
            guard permission == .authorized || permission == .limited else {
                throw Problem("Cho phép thêm video vào Ảnh trong Cài đặt iPhone.")
            }
            for (index, clip) in batch.enumerated() {
                try Task.checkCancellation()
                if foregroundOnly && (!automatic || UIApplication.shared.applicationState != .active) { break }
                let download = try endpoint(pc, clip.downloadUrl, prefix: "/api/file/")
                let ack = try endpoint(pc, clip.savedUrl, prefix: "/api/saved/")
                status = "Đang nhận \(index + 1)/\(batch.count) · \(clip.title)"
                // Retry the confirmation, not the Photos import, after a connection failure.
                let key = "pending:" + clip.savedUrl
                if !UserDefaults.standard.bool(forKey: key) {
                    try await saveToPhotos(clip, from: download)
                    UserDefaults.standard.set(true, forKey: key)
                    saved += 1
                }
                var request = URLRequest(url: ack)
                request.httpMethod = "POST"
                status = "Đã lưu vào Ảnh · Đang xác nhận với PC"
                let (_, result) = try await session.data(for: request)
                try check(result)
                UserDefaults.standard.removeObject(forKey: key)
                clips.removeAll { $0.id == clip.id }
                status = "Đã lưu \(saved) video trong phiên này"
            }
        } catch {
            self.error = error.localizedDescription
            automatic = false
        }
    }
}

struct ReceiverView: View {
    @StateObject private var model = Receiver()
    @FocusState private var typing: Bool
    var body: some View {
        NavigationStack {
            ScrollView {
                VStack(alignment: .leading, spacing: 20) {
                    HStack {
                        Image(systemName: "square.and.arrow.down.fill").foregroundStyle(.blue)
                        Text("iSyncDrop").bold()
                        Spacer()
                        Text("by HYDB").font(.caption.bold()).foregroundStyle(.cyan)
                    }.font(.title)
                    VStack(alignment: .leading, spacing: 14) {
                        Label("Máy tính của bạn", systemImage: "desktopcomputer").font(.headline)
                        TextField("192.168.1.147:5050", text: $model.address)
                            .keyboardType(.URL).autocorrectionDisabled().textInputAutocapitalization(.never)
                            .textFieldStyle(.roundedBorder).focused($typing).disabled(model.busy || model.automatic)
                        Button("Kiểm tra kết nối") {
                            typing = false
                            Task { await model.sync(receive: false) }
                        }.disabled(model.busy)
                        Toggle("Tự nhận khi mở app", isOn: $model.automatic)
                            .tint(.blue).disabled(model.address.isEmpty)
                        Text("Chỉ bật với PC tin cậy. Giữ app trên màn hình để nhận video mới mỗi 5 giây.")
                            .font(.footnote).foregroundStyle(.secondary)
                    }.padding().background(.thinMaterial, in: RoundedRectangle(cornerRadius: 20))
                    HStack {
                        if model.busy { ProgressView() }
                        Text(model.status).font(.subheadline)
                    }
                    if let error = model.error { Text(error).foregroundStyle(.orange) }
                    Button {
                        typing = false
                        Task { await model.sync(receive: true) }
                    } label: {
                        Label("Lưu tất cả vào Ảnh", systemImage: "photo.on.rectangle.angled")
                            .frame(maxWidth: .infinity).padding(.vertical, 8)
                    }.buttonStyle(.borderedProminent).disabled(model.busy || model.address.isEmpty)
                    ForEach(model.clips) { clip in
                        HStack {
                            Image(systemName: "film").foregroundStyle(.blue)
                            Text(clip.title).lineLimit(2)
                            Spacer()
                            Text(ByteCountFormatter.string(fromByteCount: clip.bytes, countStyle: .file))
                                .font(.caption).foregroundStyle(.secondary)
                        }
                    }
                }.padding(22)
            }
            .background(Color(red: 0.045, green: 0.065, blue: 0.11).ignoresSafeArea())
            .scrollDismissesKeyboard(.interactively)
            .onOpenURL { url in
                guard !model.busy, url.scheme == "isyncdrophydb", url.host == "connect",
                      let raw = URLComponents(url: url, resolvingAgainstBaseURL: false)?.queryItems?.first(where: { $0.name == "pc" })?.value,
                      let pc = Receiver.verified(raw) else { return }
                model.automatic = false
                model.address = pc.absoluteString
                model.clips = []
                model.error = nil
                model.status = "Kiểm tra địa chỉ PC trước khi nhận."
            }
            .task {
                while !Task.isCancelled {
                    if UIApplication.shared.applicationState == .active && model.automatic && !model.busy {
                        await model.sync(receive: true, foregroundOnly: true)
                    }
                    do { try await Task.sleep(for: .seconds(5)) } catch { return }
                }
            }
        }
    }
}
