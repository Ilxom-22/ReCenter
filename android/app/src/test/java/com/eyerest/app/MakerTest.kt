package com.eyerest.app

import org.junit.Assert.assertEquals
import org.junit.Test

class MakerTest {
    @Test fun `finds the maker whatever the spelling`() {
        val names = mapOf("Xiaomi" to Maker.XIAOMI, "POCO" to Maker.XIAOMI, "realme" to Maker.OPPO, "OnePlus" to Maker.OPPO, "vivo" to Maker.VIVO, "HUAWEI" to Maker.HUAWEI,
            "HONOR" to Maker.HONOR, "TECNO MOBILE LIMITED" to Maker.TRANSSION, "INFINIX" to Maker.TRANSSION, "samsung" to Maker.SAMSUNG, "Google" to Maker.OTHER, "" to Maker.OTHER)
        for ((name, maker) in names) assertEquals(name, maker, Maker.of(name))
    }

    @Test fun `every page is a full component name`() {
        for (page in Maker.entries.flatMap { it.autostartPages + it.batteryPages }) assertEquals(page, 1, page.count { it == '/' })
    }
}
