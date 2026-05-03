package com.example.lr13

import androidx.room.Database
import androidx.room.RoomDatabase
import com.example.lr13.NoteDao
import com.example.lr13.NoteEntity

@Database(
    entities = [NoteEntity::class],
    version = 1,
    exportSchema = false
)
abstract class AppDatabase : RoomDatabase() {
    abstract fun noteDao(): NoteDao
}