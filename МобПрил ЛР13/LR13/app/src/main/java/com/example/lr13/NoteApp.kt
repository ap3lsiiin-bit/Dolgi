package com.example.lr13

import android.app.Application
import androidx.room.Room
import com.example.lr13.AppDatabase

class NotesApp : Application() {
    val database: AppDatabase by lazy {
        Room.databaseBuilder(
            this,
            AppDatabase::class.java,
            "notes_db"
        )
            .fallbackToDestructiveMigration()
            .build()
    }
}