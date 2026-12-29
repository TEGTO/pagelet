#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#include "internal.h"

typedef struct
{
    HANDLE file;
    int64_t size;
    FILETIME written;
    const fz_buffer *added;
    unsigned char buffer[64 * 1024];
} shared_file;

static int next_block(fz_context *ctx, fz_stream *stream, size_t max)
{
    shared_file *state = stream->state;
    DWORD read = 0;
    (void)max;
    if (stream->pos >= state->size)
    {
        size_t from = (size_t)(stream->pos - state->size);
        if (from >= state->added->len)
            return EOF;

        stream->rp = state->added->data + from;
        stream->wp = state->added->data + state->added->len;
        stream->pos += stream->wp - stream->rp;
        return *stream->rp++;
    }

    if (!ReadFile(state->file, state->buffer, sizeof state->buffer, &read, NULL))
        fz_throw(ctx, FZ_ERROR_SYSTEM, "read failed (Windows error %lu)", GetLastError());

    read = (DWORD)fz_mini64(read, state->size - stream->pos); // another program may be adding to it
    stream->rp = state->buffer;
    stream->wp = state->buffer + read;
    stream->pos += read;
    return read == 0 ? EOF : *stream->rp++;
}

static void seek_to(fz_context *ctx, fz_stream *stream, int64_t offset, int whence)
{
    shared_file *state = stream->state;
    LARGE_INTEGER distance, position;
    if (whence == SEEK_END)
        offset += state->size + (int64_t)state->added->len;
    distance.QuadPart = offset;
    if (!SetFilePointerEx(state->file, distance, &position, FILE_BEGIN))
        fz_throw(ctx, FZ_ERROR_SYSTEM, "seek failed (Windows error %lu)", GetLastError());

    stream->pos = position.QuadPart;
    stream->rp = stream->wp = state->buffer;
}

static void drop_file(fz_context *ctx, void *state)
{
    CloseHandle(((shared_file *)state)->file);
    fz_free(ctx, state);
}

// MuPDF's own fz_open_file would lock the PDF against being replaced or deleted while it is open here.
fz_stream *pgl_open_shared_file(fz_context *ctx, const wchar_t *path, fz_buffer *added)
{
    shared_file *state;
    fz_stream *stream;
    LARGE_INTEGER size;
    FILETIME written;
    HANDLE file = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, NULL, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, NULL);
    if (file == INVALID_HANDLE_VALUE)
        fz_throw(ctx, FZ_ERROR_SYSTEM, "cannot open the file (Windows error %lu)", GetLastError());

    if (!GetFileSizeEx(file, &size) || !GetFileTime(file, NULL, NULL, &written))
    {
        DWORD error = GetLastError();
        CloseHandle(file);
        fz_throw(ctx, FZ_ERROR_SYSTEM, "cannot read the file (Windows error %lu)", error);
    }

    state = fz_malloc_no_throw(ctx, sizeof *state);
    if (!state)
    {
        CloseHandle(file);
        fz_throw(ctx, FZ_ERROR_SYSTEM, "out of memory");
    }

    state->file = file;
    state->added = added;
    state->size = size.QuadPart;
    state->written = written;
    stream = fz_new_stream(ctx, state, next_block, drop_file); // drops the state itself when it fails
    stream->seek = seek_to;
    return stream;
}

int64_t pgl_original_size(fz_context *ctx, fz_stream *stream)
{
    shared_file *state = stream->state;
    FILETIME written;
    if (!GetFileTime(state->file, NULL, NULL, &written) || CompareFileTime(&written, &state->written) != 0)
        fz_throw(ctx, FZ_ERROR_SYSTEM, "another program has changed the file");
    return state->size;
}