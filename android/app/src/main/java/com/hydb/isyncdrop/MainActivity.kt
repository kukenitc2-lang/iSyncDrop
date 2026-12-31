package com.hydb.isyncdrop

import android.Manifest
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.os.Build
import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.compose.setContent
import androidx.activity.result.contract.ActivityResultContracts
import androidx.activity.result.PickVisualMediaRequest
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.Card
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Surface
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.PasswordVisualTransformation
import androidx.compose.ui.unit.dp
import androidx.core.content.ContextCompat
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import java.util.Locale

/** UI strings for the MVP: Vietnamese (default) + English. Rest of the 10 Windows languages follow later. */
private class UiStrings(private val en: Boolean) {
    val title = "iSyncDrop"
    val subtitle = if (en) "Receive videos from your PC · send files to your PC (same LAN/Tailscale)" else "Nhận video từ PC · gửi file lên PC (cùng LAN/Tailscale)"
    val pcAddress = if (en) "PC address (QR or IP:port)" else "Địa chỉ PC (QR hoặc IP:cổng)"
    val secret = if (en) "Secret Key (leave empty in QR Quick Connect)" else "Secret Key (bỏ trống khi dùng Kết nối nhanh QR)"
    val quickNoKey = if (en) "Quick Connect (no key)" else "Kết nối nhanh (không khóa)"
    val connect = if (en) "Connect" else "Kết nối"
    val scanQr = if (en) "Scan PC QR code" else "Quét mã QR trên PC"
    val refresh = if (en) "Refresh" else "Tải lại"
    val saveAll = if (en) "Save all" else "Lưu tất cả"
    val pickFiles = if (en) "Pick photos/videos to send" else "Chọn ảnh/video để gửi lên PC"
    val uploadPending = if (en) "Upload to PC" else "Gửi lên PC"
    val clear = if (en) "Clear" else "Xóa"
    val autoCheck = if (en) "Auto-check every 5s (app open)" else "Tự kiểm tra mỗi 5 giây (khi app mở)"
    val save = if (en) "Save" else "Lưu"
    val noFiles = if (en) "No videos waiting on the PC." else "PC không có video nào đang chờ."
    val lanHint = if (en) "Use only on a trusted home/office Wi-Fi. Never port-forward the PC server to the Internet."
        else "Chỉ dùng trên Wi-Fi nhà/cơ quan tin cậy. Không mở cổng PC ra Internet."
    val cameraDenied = if (en) "Camera permission denied — type the PC address manually." else "Chưa cấp quyền camera — hãy nhập tay địa chỉ PC."
    fun waiting(n: Int) = if (en) "Waiting on PC ($n)" else "Đang chờ trên PC ($n)"
    fun connectedTo(url: String, pending: Int) =
        if (en) "Connected to $url · $pending file(s) waiting" else "Đã nối tới $url · $pending file đang chờ"
    fun connectFailed(msg: String?) =
        if (en) "Cannot connect. Check Wi-Fi and the PC address. (${msg ?: ""})"
        else "Không kết nối được. Kiểm tra Wi-Fi và địa chỉ PC. (${msg ?: ""})"
    fun downloading(i: Int, n: Int, name: String) =
        if (en) "Downloading $i/$n: $name" else "Đang tải $i/$n: $name"
    fun saved(name: String) = if (en) "Saved: $name" else "Đã lưu: $name"
    fun savedAll(n: Int) = if (en) "Saved $n file(s) to your library." else "Đã lưu $n file vào thư viện."
    fun uploaded(n: Int) = if (en) "Uploaded $n file(s) to the PC Inbox." else "Đã gửi $n file lên Inbox của PC."
    fun pendingShare(n: Int) = if (en) "$n file(s) ready to send to the PC:" else "$n file sẵn sàng gửi lên PC:"
    fun qrFilled(url: String) = if (en) "QR read: $url — tap Connect." else "Đã đọc QR: $url — bấm Kết nối."
    fun error(msg: String?) = if (en) "Error: ${msg ?: ""}" else "Lỗi: ${msg ?: ""}"
}

private fun fmtSize(bytes: Long): String = when {
    bytes >= 1024 * 1024 -> String.format(Locale.US, "%.1f MB", bytes / 1048576.0)
    bytes >= 1024 -> String.format(Locale.US, "%.1f KB", bytes / 1024.0)
    else -> "$bytes B"
}

class MainActivity : ComponentActivity() {

    private var sharedUris by mutableStateOf<List<Uri>>(emptyList())

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        sharedUris = extractShareUris(intent)
        setContent {
            MaterialTheme {
                Surface(modifier = Modifier.fillMaxSize()) {
                    AppRoot(sharedUris)
                }
            }
        }
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        setIntent(intent)
        sharedUris = extractShareUris(intent)
    }

    @Suppress("DEPRECATION")
    private fun extractShareUris(intent: Intent?): List<Uri> {
        if (intent == null) return emptyList()
        return when (intent.action) {
            Intent.ACTION_SEND -> {
                val uri: Uri? = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
                    intent.getParcelableExtra(Intent.EXTRA_STREAM, Uri::class.java)
                } else {
                    intent.getParcelableExtra(Intent.EXTRA_STREAM)
                }
                listOfNotNull(uri)
            }
            Intent.ACTION_SEND_MULTIPLE -> {
                val uris: ArrayList<Uri>? = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
                    intent.getParcelableArrayListExtra(Intent.EXTRA_STREAM, Uri::class.java)
                } else {
                    intent.getParcelableArrayListExtra(Intent.EXTRA_STREAM)
                }
                uris ?: emptyList()
            }
            else -> emptyList()
        }
    }
}

@Composable
private fun AppRoot(sharedUris: List<Uri>) {
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val prefs = remember { context.getSharedPreferences("isyncdrop", Context.MODE_PRIVATE) }

    var en by remember { mutableStateOf((prefs.getString("lang", "vi") ?: "vi") == "en") }
    val t = remember(en) { UiStrings(en) }

    var address by remember { mutableStateOf(prefs.getString("base", "") ?: "") }
    var secret by remember { mutableStateOf(prefs.getString("secret", "") ?: "") }
    var quick by remember { mutableStateOf(prefs.getBoolean("quick", false)) }
    var connected by remember { mutableStateOf(false) }
    var autoCheck by remember { mutableStateOf(true) }
    var busy by remember { mutableStateOf(false) }
    var status by remember { mutableStateOf("") }
    var files by remember { mutableStateOf<List<RemoteFile>>(emptyList()) }
    var pendingUploads by remember { mutableStateOf<List<Uri>>(emptyList()) }
    var showScanner by remember { mutableStateOf(false) }

    LaunchedEffect(sharedUris) {
        if (sharedUris.isNotEmpty()) pendingUploads = sharedUris
    }

    fun client(): ApiClient = ApiClient(address, secret, quick)

    fun persistAndConnect() {
        val base = ApiClient.normalizeBaseUrl(address)
        address = base
        prefs.edit()
            .putString("base", base)
            .putString("secret", secret)
            .putBoolean("quick", quick)
            .putString("lang", if (en) "en" else "vi")
            .apply()
        scope.launch {
            busy = true
            try {
                val c = ApiClient(base, secret, quick)
                val pending = c.ping()
                files = c.list()
                connected = true
                status = t.connectedTo(base, pending)
            } catch (e: Exception) {
                connected = false
                files = emptyList()
                status = t.connectFailed(e.message)
            } finally {
                busy = false
            }
        }
    }

    fun refreshList() {
        if (!connected) return
        scope.launch {
            busy = true
            try {
                files = client().list()
            } catch (e: Exception) {
                status = t.error(e.message)
            } finally {
                busy = false
            }
        }
    }

    fun saveOne(file: RemoteFile) {
        scope.launch {
            busy = true
            try {
                val c = client()
                status = t.downloading(1, 1, file.name)
                c.downloadToLibrary(context.contentResolver, file)
                c.markSaved(file)
                status = t.saved(file.name)
                files = c.list()
            } catch (e: Exception) {
                status = t.error(e.message)
            } finally {
                busy = false
            }
        }
    }

    fun saveAll() {
        val snapshot = files.toList()
        if (snapshot.isEmpty()) return
        scope.launch {
            busy = true
            try {
                val c = client()
                snapshot.forEachIndexed { idx, f ->
                    status = t.downloading(idx + 1, snapshot.size, f.name)
                    c.downloadToLibrary(context.contentResolver, f)
                    c.markSaved(f)
                }
                status = t.savedAll(snapshot.size)
                files = c.list()
            } catch (e: Exception) {
                status = t.error(e.message)
            } finally {
                busy = false
            }
        }
    }

    fun uploadPending() {
        val uris = pendingUploads.toList()
        if (uris.isEmpty()) return
        scope.launch {
            busy = true
            try {
                val c = client()
                uris.forEach { c.upload(context.contentResolver, it) }
                pendingUploads = emptyList()
                status = t.uploaded(uris.size)
            } catch (e: Exception) {
                status = t.error(e.message)
            } finally {
                busy = false
            }
        }
    }

    // Phase A1 parity with iOS: foreground only, re-check every 5 seconds while open.
    LaunchedEffect(connected, autoCheck, address, secret, quick) {
        if (connected && autoCheck) {
            while (true) {
                delay(5000)
                runCatching { files = client().list() }
            }
        }
    }

    val cameraPermission = rememberLauncherForActivityResult(
        ActivityResultContracts.RequestPermission()
    ) { granted ->
        if (granted) showScanner = true else status = t.cameraDenied
    }
    val scan = {
        if (ContextCompat.checkSelfPermission(context, Manifest.permission.CAMERA) ==
            PackageManager.PERMISSION_GRANTED
        ) {
            showScanner = true
        } else {
            cameraPermission.launch(Manifest.permission.CAMERA)
        }
    }
    val picker = rememberLauncherForActivityResult(
        ActivityResultContracts.PickMultipleVisualMedia()
    ) { uris: List<Uri> ->
        if (uris.isNotEmpty()) pendingUploads = uris
    }

    Column(
        modifier = Modifier
            .fillMaxSize()
            .verticalScroll(rememberScrollState())
            .padding(16.dp),
        verticalArrangement = Arrangement.spacedBy(10.dp),
    ) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Text(t.title, style = MaterialTheme.typography.headlineSmall, fontWeight = FontWeight.Bold)
            Spacer(Modifier.weight(1f))
            TextButton(onClick = {
                en = !en
                prefs.edit().putString("lang", if (en) "en" else "vi").apply()
            }) { Text(if (en) "VI" else "EN") }
        }
        Text(t.subtitle, style = MaterialTheme.typography.bodyMedium)

        OutlinedTextField(
            value = address,
            onValueChange = { address = it },
            label = { Text(t.pcAddress) },
            singleLine = true,
            modifier = Modifier.fillMaxWidth(),
        )
        OutlinedTextField(
            value = secret,
            onValueChange = { secret = it },
            label = { Text(t.secret) },
            singleLine = true,
            visualTransformation = PasswordVisualTransformation(),
            modifier = Modifier.fillMaxWidth(),
        )
        Row(verticalAlignment = Alignment.CenterVertically) {
            Switch(checked = quick, onCheckedChange = { quick = it })
            Text(t.quickNoKey, modifier = Modifier.padding(start = 8.dp))
        }

        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            Button(onClick = { persistAndConnect() }, enabled = !busy, modifier = Modifier.weight(1f)) {
                Text(t.connect)
            }
            OutlinedButton(onClick = scan, modifier = Modifier.weight(1f)) {
                Text(t.scanQr)
            }
        }

        if (showScanner) {
            Card(modifier = Modifier.fillMaxWidth()) {
                Column(modifier = Modifier.padding(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    QrScannerView(modifier = Modifier.fillMaxWidth().height(300.dp)) { text ->
                        val base = ApiClient.normalizeBaseUrl(text)
                        address = base
                        showScanner = false
                        status = t.qrFilled(base)
                    }
                    OutlinedButton(onClick = { showScanner = false }, modifier = Modifier.fillMaxWidth()) {
                        Text(t.clear)
                    }
                }
            }
        }

        if (status.isNotBlank()) {
            Text(status, color = MaterialTheme.colorScheme.primary)
        }

        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            OutlinedButton(onClick = { refreshList() }, enabled = connected && !busy, modifier = Modifier.weight(1f)) {
                Text(t.refresh)
            }
            Button(onClick = { saveAll() }, enabled = connected && !busy && files.isNotEmpty(), modifier = Modifier.weight(1f)) {
                Text(t.saveAll)
            }
        }
        OutlinedButton(
            onClick = {
                picker.launch(
                    PickVisualMediaRequest(
                        ActivityResultContracts.PickVisualMedia.ImageAndVideo
                    )
                )
            },
            modifier = Modifier.fillMaxWidth(),
        ) { Text(t.pickFiles) }

        Row(verticalAlignment = Alignment.CenterVertically) {
            Switch(checked = autoCheck, onCheckedChange = { autoCheck = it })
            Text(t.autoCheck, modifier = Modifier.padding(start = 8.dp))
        }

        if (pendingUploads.isNotEmpty()) {
            Card(modifier = Modifier.fillMaxWidth()) {
                Column(modifier = Modifier.padding(12.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    Text(t.pendingShare(pendingUploads.size), fontWeight = FontWeight.SemiBold)
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        Button(onClick = { uploadPending() }, enabled = connected && !busy, modifier = Modifier.weight(1f)) {
                            Text(t.uploadPending)
                        }
                        OutlinedButton(onClick = { pendingUploads = emptyList() }) { Text(t.clear) }
                    }
                }
            }
        }

        Text(t.waiting(files.size), style = MaterialTheme.typography.titleMedium)
        if (files.isEmpty()) {
            Text(t.noFiles)
        }
        files.forEach { f ->
            Card(modifier = Modifier.fillMaxWidth()) {
                Column(modifier = Modifier.padding(12.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
                    Text(f.name, fontWeight = FontWeight.SemiBold)
                    Text(fmtSize(f.sizeBytes))
                    Button(onClick = { saveOne(f) }, enabled = !busy) { Text(t.save) }
                }
            }
        }

        Text(t.lanHint, style = MaterialTheme.typography.bodySmall)
    }
}
