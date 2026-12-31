package com.hydb.isyncdrop

import android.content.ContentResolver
import android.content.ContentValues
import android.net.Uri
import android.os.Build
import android.os.Environment
import android.provider.MediaStore
import android.provider.OpenableColumns
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import okhttp3.MediaType.Companion.toMediaTypeOrNull
import okhttp3.MultipartBody
import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.RequestBody
import okhttp3.RequestBody.Companion.toRequestBody
import okio.BufferedSink
import org.json.JSONArray
import org.json.JSONObject
import java.io.IOException
import java.util.concurrent.TimeUnit

/** One file currently waiting in the PC Outbox, as reported by /api/list. */
data class RemoteFile(
    val name: String,
    val sizeBytes: Long,
    val sizeMB: Double,
    val downloadUrl: String,
    val savedUrl: String,
)

/**
 * Minimal client for the PC companion HTTP API (Services/LocalApiServer.cs):
 *   GET  /api/ping
 *   GET  /api/list
 *   GET  /api/file/{name}?consume=…        (we never use consume; we POST saved instead)
 *   POST /api/saved/{fileName}?version=…   (after the file is stored on the phone)
 *   POST /api/upload                        (multipart, single field "file", one per request)
 *
 * Auth: header X-Secret-Key unless the PC is in key-less Quick-Connect (QR) mode.
 */
class ApiClient(
    baseUrl: String,
    private val secretKey: String,
    private val quickNoKey: Boolean,
) {
    val baseUrl: String = normalizeBaseUrl(baseUrl)

    private val http = OkHttpClient.Builder()
        .connectTimeout(8, TimeUnit.SECONDS)
        .readTimeout(120, TimeUnit.SECONDS)
        .writeTimeout(120, TimeUnit.SECONDS)
        .build()

    private fun request(path: String): Request.Builder {
        val b = Request.Builder().url(baseUrl + path)
        if (!quickNoKey && secretKey.isNotBlank()) b.header("X-Secret-Key", secretKey.trim())
        return b
    }

    suspend fun ping(): Int = withContext(Dispatchers.IO) {
        http.newCall(request("/api/ping").get().build()).execute().use { resp ->
            if (!resp.isSuccessful) throw IOException("HTTP ${resp.code}")
            val pending = JSONObject(resp.body?.string().orEmpty()).optInt("pendingFiles", 0)
            pending
        }
    }

    suspend fun list(): List<RemoteFile> = withContext(Dispatchers.IO) {
        http.newCall(request("/api/list").get().build()).execute().use { resp ->
            if (!resp.isSuccessful) throw IOException("HTTP ${resp.code}")
            val arr = JSONArray(resp.body?.string().orEmpty())
            List(arr.length()) { i ->
                val o = arr.getJSONObject(i)
                RemoteFile(
                    name = o.optString("fileName"),
                    sizeBytes = o.optLong("bytes"),
                    sizeMB = o.optDouble("sizeMB"),
                    downloadUrl = o.optString("downloadUrl"),
                    savedUrl = o.optString("savedUrl"),
                )
            }
        }
    }

    /** Download [file] and store it in Movies/iSyncDrop via MediaStore. Returns the new content uri. */
    suspend fun downloadToLibrary(resolver: ContentResolver, file: RemoteFile): Uri =
        withContext(Dispatchers.IO) {
            val values = ContentValues().apply {
                put(MediaStore.Video.Media.DISPLAY_NAME, file.name)
                put(MediaStore.Video.Media.MIME_TYPE, "video/mp4")
                put(
                    MediaStore.Video.Media.RELATIVE_PATH,
                    Environment.DIRECTORY_MOVIES + "/iSyncDrop",
                )
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
                    put(MediaStore.Video.Media.IS_PENDING, 1)
                }
            }
            val collection =
                MediaStore.Video.Media.getContentUri(MediaStore.VOLUME_EXTERNAL_PRIMARY)
            val uri = resolver.insert(collection, values)
                ?: throw IOException("MediaStore insert failed")
            try {
                http.newCall(request(file.downloadUrl).get().build()).execute().use { resp ->
                    if (!resp.isSuccessful) throw IOException("HTTP ${resp.code}")
                    val body = resp.body ?: throw IOException("Empty response")
                    val out = resolver.openOutputStream(uri)
                        ?: throw IOException("No output stream for $uri")
                    body.byteStream().use { input -> out.use { input.copyTo(it) } }
                }
            } catch (e: Exception) {
                runCatching { resolver.delete(uri, null, null) }
                throw e
            }
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
                val done = ContentValues().apply {
                    put(MediaStore.Video.Media.IS_PENDING, 0)
                }
                resolver.update(uri, done, null, null)
            }
            uri
        }

    /** Tell the PC the file reached the phone library (moves it Outbox -> Done there). */
    suspend fun markSaved(file: RemoteFile) = withContext(Dispatchers.IO) {
        val req = request(file.savedUrl).post(ByteArray(0).toRequestBody(null)).build()
        http.newCall(req).execute().use { resp ->
            if (!resp.isSuccessful) throw IOException("HTTP ${resp.code}")
        }
    }

    /** Upload one picked/shared file to the PC Inbox. Server accepts exactly one file per request. */
    suspend fun upload(resolver: ContentResolver, uri: Uri) = withContext(Dispatchers.IO) {
        val (displayName, size) = queryDisplayName(resolver, uri)
        val mime = resolver.getType(uri) ?: "application/octet-stream"
        val body = streamRequestBody(resolver, uri, mime, size)
        val multipart = MultipartBody.Builder()
            .setType(MultipartBody.FORM)
            .addFormDataPart("file", displayName, body)
            .build()
        val req = request("/api/upload").post(multipart).build()
        http.newCall(req).execute().use { resp ->
            if (!resp.isSuccessful) throw IOException("HTTP ${resp.code}")
        }
    }

    private fun streamRequestBody(
        resolver: ContentResolver,
        uri: Uri,
        mime: String,
        knownSize: Long,
    ): RequestBody {
        val mediaType = mime.toMediaTypeOrNull()
        return object : RequestBody() {
            override fun contentType() = mediaType
            override fun contentLength(): Long = knownSize
            override fun writeTo(sink: BufferedSink) {
                val input = resolver.openInputStream(uri)
                    ?: throw IOException("Cannot open $uri")
                input.use { sink.write(it.readBytes()) }
            }
        }
    }

    private fun queryDisplayName(resolver: ContentResolver, uri: Uri): Pair<String, Long> {
        var name = uri.lastPathSegment?.substringAfterLast('/') ?: "file"
        var size = -1L
        resolver.query(uri, null, null, null, null)?.use { c ->
            if (c.moveToFirst()) {
                val ni = c.getColumnIndex(OpenableColumns.DISPLAY_NAME)
                val si = c.getColumnIndex(OpenableColumns.SIZE)
                if (ni >= 0) c.getString(ni)?.let { name = it }
                if (si >= 0) size = c.getLong(si)
            }
        }
        return name to size
    }

    companion object {
        /**
         * Accepts a QR payload ("http://192.168.1.10:5050/…"), a full URL, or a bare
         * "192.168.1.10[:5050]" host and returns scheme://host[:port] with default port 5050.
         */
        fun normalizeBaseUrl(raw: String): String {
            var s = raw.trim()
            if (s.isEmpty()) return ""
            val withScheme = if (s.startsWith("http://") || s.startsWith("https://")) s else "http://$s"
            val origin = Regex("""^(https?://[^/]+)""").find(withScheme)?.groupValues?.get(1) ?: withScheme
            return if (origin.substringAfter("://").contains(":")) origin else "$origin:5050"
        }
    }
}
