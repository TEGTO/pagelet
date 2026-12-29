#pragma once

#include <mupdf/fitz.h>
#include <mupdf/pdf.h>

fz_stream *pgl_open_shared_file(fz_context *ctx, const wchar_t *path);
void pgl_install_system_fonts(fz_context *ctx);