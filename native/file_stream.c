#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#include "internal.h"

typedef struct
{
    HANDLE file;
    unsigned char buffer[64 * 1024];
} shared_file;

static int next_block(fz_context *ctx, fz_stream *stream, size_t max)
{
    shared_file *state = stream->state;
    DWORD read = 0;
    (void)max;
    if (!ReadFile(state->file, state->buffer, sizeof state->buffer, &read, NULL))
        fz_throw(ctx, FZ_ERROR_SYSTEM, "read failed (Windows error %lu)", GetLastError());

    stream->rp = state->buffer;
    stream->wp = state->buffer + read;
    stream->pos += read;
    return read == 0 ? EOF : *stream->rp++;
}

static void seek_to(fz_context *ctx, fz_stream *stream, int64_t offset, int whence)
{
    shared_file *state = stream->state;
    LARGE_INTEGER distance, position;
    distance.QuadPart = offset;
    if (!SetFilePointerEx(state->file, distance, &position, whence == SEEK_END ? FILE_END : FILE_BEGIN))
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
fz_stream *pgl_open_shared_file(fz_context *ctx, const wchar_t *path)
{
    shared_file *state;
    fz_stream *stream;
    HANDLE file = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, NULL, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, NULL);
    if (file == INVALID_HANDLE_VALUE)
        fz_throw(ctx, FZ_ERROR_SYSTEM, "cannot open the file (Windows error %lu)", GetLastError());

    state = fz_malloc_no_throw(ctx, sizeof *state);
    if (!state)
    {
        CloseHandle(file);
        fz_throw(ctx, FZ_ERROR_SYSTEM, "out of memory");
    }

    state->file = file;
    stream = fz_new_stream(ctx, state, next_block, drop_file); // drops the state itself when it fails
    stream->seek = seek_to;
    return stream;
}