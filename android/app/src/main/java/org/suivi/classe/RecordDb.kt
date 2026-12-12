package org.suivi.classe

import android.content.ContentValues
import android.content.Context
import android.database.sqlite.SQLiteDatabase
import android.database.sqlite.SQLiteOpenHelper
import org.json.JSONArray
import org.json.JSONObject

private fun optStringOrNull(obj: JSONObject, key: String): String? =
    if (obj.isNull(key)) null else obj.getString(key)

class RecordDb(context: Context) : SQLiteOpenHelper(context, "suivi-records.db", null, 1) {

    override fun onCreate(db: SQLiteDatabase) {
        db.execSQL("CREATE TABLE IF NOT EXISTS records (type TEXT NOT NULL, id TEXT NOT NULL, data TEXT, " +
            "ver INTEGER NOT NULL DEFAULT 0, dirty INTEGER NOT NULL DEFAULT 0, deleted INTEGER NOT NULL DEFAULT 0, " +
            "PRIMARY KEY (type, id))")
        db.execSQL("CREATE TABLE IF NOT EXISTS kv (key TEXT PRIMARY KEY, value TEXT NOT NULL)")
    }

    override fun onUpgrade(db: SQLiteDatabase, oldVersion: Int, newVersion: Int) {}

    @Synchronized
    fun applyLocal(ops: JSONArray) {
        val db = writableDatabase
        db.beginTransaction()
        try {
            for (k in 0 until ops.length()) {
                val op = ops.getJSONObject(k)
                val type = op.getString("t")
                val id = op.getString("i")
                val deleted = op.optBoolean("x", false)
                val data = if (deleted) null else optStringOrNull(op, "d")
                val base = currentVersion(db, type, id)
                upsert(db, type, id, data, base, dirty = true, deleted = deleted)
            }
            db.setTransactionSuccessful()
        } finally {
            db.endTransaction()
        }
    }

    @Synchronized
    fun activeRecordsJson(): String {
        val array = JSONArray()
        readableDatabase.rawQuery("SELECT type, id, data FROM records WHERE deleted = 0 ORDER BY rowid", null).use { c ->
            while (c.moveToNext()) {
                array.put(JSONObject().put("type", c.getString(0)).put("id", c.getString(1)).put("data", c.getString(2)))
            }
        }
        return array.toString()
    }

    @Synchronized
    fun dirtyPush(): JSONArray {
        val array = JSONArray()
        readableDatabase.rawQuery("SELECT type, id, data, deleted, ver FROM records WHERE dirty = 1", null).use { c ->
            while (c.moveToNext()) {
                val deleted = c.getInt(3) != 0
                array.put(JSONObject()
                    .put("t", c.getString(0))
                    .put("i", c.getString(1))
                    .put("d", if (deleted || c.isNull(2)) JSONObject.NULL else c.getString(2))
                    .put("x", deleted)
                    .put("base", c.getLong(4)))
            }
        }
        return array
    }

    @Synchronized
    fun markAccepted(type: String, id: String, version: Long) {
        val values = ContentValues().apply {
            put("ver", version)
            put("dirty", 0)
        }
        writableDatabase.update("records", values, "type = ? AND id = ?", arrayOf(type, id))
    }

    @Synchronized
    fun applyServerIfClean(type: String, id: String, data: String?, deleted: Boolean, version: Long): Boolean {
        val db = writableDatabase
        if (isDirty(db, type, id)) return false
        upsert(db, type, id, data, version, dirty = false, deleted = deleted)
        return true
    }

    @Synchronized
    fun applyServer(type: String, id: String, data: String?, deleted: Boolean, version: Long) {
        upsert(writableDatabase, type, id, data, version, dirty = false, deleted = deleted)
    }

    @Synchronized
    fun setVersion(type: String, id: String, version: Long) {
        val values = ContentValues().apply { put("ver", version) }
        writableDatabase.update("records", values, "type = ? AND id = ?", arrayOf(type, id))
    }

    @Synchronized
    fun recordData(type: String, id: String): String? {
        readableDatabase.rawQuery("SELECT data FROM records WHERE type = ? AND id = ?", arrayOf(type, id)).use { c ->
            return if (c.moveToFirst() && !c.isNull(0)) c.getString(0) else null
        }
    }

    @Synchronized
    fun kvAllJson(): String {
        val obj = JSONObject()
        readableDatabase.rawQuery("SELECT key, value FROM kv", null).use { c ->
            while (c.moveToNext()) obj.put(c.getString(0), c.getString(1))
        }
        return obj.toString()
    }

    @Synchronized
    fun kvGet(key: String): String? {
        readableDatabase.rawQuery("SELECT value FROM kv WHERE key = ?", arrayOf(key)).use { c ->
            return if (c.moveToFirst()) c.getString(0) else null
        }
    }

    @Synchronized
    fun kvSet(key: String, value: String) {
        val values = ContentValues().apply {
            put("key", key)
            put("value", value)
        }
        writableDatabase.insertWithOnConflict("kv", null, values, SQLiteDatabase.CONFLICT_REPLACE)
    }

    @Synchronized
    fun kvDelete(key: String) {
        writableDatabase.delete("kv", "key = ?", arrayOf(key))
    }

    private fun currentVersion(db: SQLiteDatabase, type: String, id: String): Long {
        db.rawQuery("SELECT ver FROM records WHERE type = ? AND id = ?", arrayOf(type, id)).use { c ->
            return if (c.moveToFirst()) c.getLong(0) else 0L
        }
    }

    private fun isDirty(db: SQLiteDatabase, type: String, id: String): Boolean {
        db.rawQuery("SELECT dirty FROM records WHERE type = ? AND id = ?", arrayOf(type, id)).use { c ->
            return c.moveToFirst() && c.getInt(0) != 0
        }
    }

    private fun upsert(db: SQLiteDatabase, type: String, id: String, data: String?, version: Long, dirty: Boolean, deleted: Boolean) {
        val values = ContentValues().apply {
            put("type", type)
            put("id", id)
            if (data == null) putNull("data") else put("data", data)
            put("ver", version)
            put("dirty", if (dirty) 1 else 0)
            put("deleted", if (deleted) 1 else 0)
        }
        db.insertWithOnConflict("records", null, values, SQLiteDatabase.CONFLICT_REPLACE)
    }
}
