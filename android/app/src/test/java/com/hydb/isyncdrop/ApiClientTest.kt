package com.hydb.isyncdrop

import org.junit.Assert.assertEquals
import org.junit.Test

class ApiClientTest {

    @Test
    fun normalize_bareHost_addsHttpAndDefaultPort() {
        assertEquals("http://192.168.1.10:5050", ApiClient.normalizeBaseUrl("192.168.1.10"))
    }

    @Test
    fun normalize_hostWithPort_keepsPort() {
        assertEquals("http://192.168.1.10:5050", ApiClient.normalizeBaseUrl("192.168.1.10:5050"))
    }

    @Test
    fun normalize_qrUrl_stripsPathToOrigin() {
        assertEquals(
            "http://192.168.1.10:5050",
            ApiClient.normalizeBaseUrl("http://192.168.1.10:5050/?quick=1"),
        )
    }

    @Test
    fun normalize_otherPort_isPreserved() {
        assertEquals("http://192.168.1.10:53317", ApiClient.normalizeBaseUrl("192.168.1.10:53317"))
    }

    @Test
    fun normalize_blank_staysBlank() {
        assertEquals("", ApiClient.normalizeBaseUrl("   "))
    }
}
