package com.example.lr11

import androidx.paging.Pager
import androidx.paging.PagingConfig
import androidx.paging.PagingData
import com.example.lr11.Post
import com.example.lr11.PostPagingSource
import com.example.lr11.RetrofitClient
import kotlinx.coroutines.flow.Flow

object PostPagingProvider {

    private val api = RetrofitClient.postApi

    fun getPostsFlow(): Flow<PagingData<Post>> {
        return Pager(
            config = PagingConfig(
                pageSize = 20,
                enablePlaceholders = false
            ),
            pagingSourceFactory = { PostPagingSource(api) }
        ).flow
    }
}