#include "internal.h"

#include <math.h>
#include <string.h>

// The side of a note's icon, in points.
#define NOTE_SIZE 20
#define TEXT_BOX_FONT_SIZE 12

// Stands for a line break in annotation texts, which are sent one per line.
#define TEXT_LINE_BREAK 0x1F
#define AUTHOR_END 0x1E

static int kind_of(enum pdf_annot_type type)
{
    switch (type)
    {
    case PDF_ANNOT_TEXT: return PGL_NOTE;
    case PDF_ANNOT_HIGHLIGHT: return PGL_HIGHLIGHT;
    case PDF_ANNOT_UNDERLINE: return PGL_UNDERLINE;
    case PDF_ANNOT_STRIKE_OUT: return PGL_STRIKE_OUT;
    case PDF_ANNOT_SQUIGGLY: return PGL_SQUIGGLY;
    case PDF_ANNOT_INK: return PGL_PEN;
    case PDF_ANNOT_FREE_TEXT: return PGL_TEXT_BOX;
    case PDF_ANNOT_SQUARE: return PGL_RECTANGLE;
    case PDF_ANNOT_LINE: return PGL_ARROW;
    default: return PGL_OTHER;
    }
}

static enum pdf_annot_type type_of(fz_context *ctx, int kind)
{
    switch (kind)
    {
    case PGL_NOTE: return PDF_ANNOT_TEXT;
    case PGL_HIGHLIGHT: return PDF_ANNOT_HIGHLIGHT;
    case PGL_UNDERLINE: return PDF_ANNOT_UNDERLINE;
    case PGL_STRIKE_OUT: return PDF_ANNOT_STRIKE_OUT;
    case PGL_SQUIGGLY: return PDF_ANNOT_SQUIGGLY;
    case PGL_PEN: return PDF_ANNOT_INK;
    case PGL_TEXT_BOX: return PDF_ANNOT_FREE_TEXT;
    case PGL_RECTANGLE:
    case PGL_FILLED_RECTANGLE: return PDF_ANNOT_SQUARE;
    case PGL_ARROW: return PDF_ANNOT_LINE;
    default: fz_throw(ctx, FZ_ERROR_ARGUMENT, "unknown kind of annotation");
    }
}

static int packed_color(int n, const float *color)
{
    float r, g, b;
    switch (n)
    {
    case 1:
        r = g = b = color[0];
        break;
    case 3:
        r = color[0], g = color[1], b = color[2];
        break;
    case 4:
        r = (1 - color[0]) * (1 - color[3]), g = (1 - color[1]) * (1 - color[3]), b = (1 - color[2]) * (1 - color[3]);
        break;
    default:
        return 0;
    }
    return ((int)(fz_clamp(r, 0, 1) * 255 + 0.5f) << 16) | ((int)(fz_clamp(g, 0, 1) * 255 + 0.5f) << 8) | (int)(fz_clamp(b, 0, 1) * 255 + 0.5f);
}

static int is_filled_square(fz_context *ctx, pdf_annot *annot)
{
    float color[4];
    int n = 0;
    if (pdf_annot_type(ctx, annot) == PDF_ANNOT_SQUARE)
        pdf_annot_interior_color(ctx, annot, &n, color);
    return n > 0;
}

static int read_color(fz_context *ctx, pdf_annot *annot)
{
    float color[4] = { 0 };
    int n = 0;
    if (pdf_annot_type(ctx, annot) == PDF_ANNOT_FREE_TEXT)
    {
        const char *font;
        float size;
        pdf_annot_default_appearance(ctx, annot, &font, &size, &n, color);
    }
    else if (is_filled_square(ctx, annot))
        pdf_annot_interior_color(ctx, annot, &n, color);
    else
        pdf_annot_color(ctx, annot, &n, color);
    return packed_color(n, color);
}

static void write_color(fz_context *ctx, pdf_annot *annot, int packed)
{
    float color[3];
    color[0] = ((packed >> 16) & 0xFF) / 255.0f;
    color[1] = ((packed >> 8) & 0xFF) / 255.0f;
    color[2] = (packed & 0xFF) / 255.0f;
    switch (pdf_annot_type(ctx, annot))
    {
    case PDF_ANNOT_FREE_TEXT:
    {
        const char *font;
        float size, before[4];
        int n;
        pdf_annot_default_appearance(ctx, annot, &font, &size, &n, before);
        pdf_set_annot_default_appearance(ctx, annot, font, size > 0 ? size : TEXT_BOX_FONT_SIZE, 3, color);
        break;
    }
    case PDF_ANNOT_LINE:
        pdf_set_annot_color(ctx, annot, 3, color);
        pdf_set_annot_interior_color(ctx, annot, 3, color); // the arrow head
        break;
    default:
        pdf_set_annot_color(ctx, annot, 3, color);
        if (is_filled_square(ctx, annot))
            pdf_set_annot_interior_color(ctx, annot, 3, color);
        break;
    }
}

// The size of the text in a text box, where other programs may leave it to us.
static float font_size(fz_context *ctx, pdf_annot *annot)
{
    const char *font;
    float size, color[4];
    int n;
    pdf_annot_default_appearance(ctx, annot, &font, &size, &n, color);
    return size > 0 ? size : TEXT_BOX_FONT_SIZE;
}

static float read_width(fz_context *ctx, pdf_annot *annot)
{
    if (pdf_annot_type(ctx, annot) == PDF_ANNOT_FREE_TEXT)
        return font_size(ctx, annot);
    return pdf_annot_has_border(ctx, annot) ? pdf_annot_border_width(ctx, annot) : 0;
}

static void write_width(fz_context *ctx, pdf_annot *annot, float width)
{
    if (pdf_annot_type(ctx, annot) == PDF_ANNOT_FREE_TEXT)
    {
        const char *font;
        float size, color[4];
        int n;
        pdf_annot_default_appearance(ctx, annot, &font, &size, &n, color);
        pdf_set_annot_default_appearance(ctx, annot, font, width, n, color);
    }
    else
        pdf_set_annot_border_width(ctx, annot, width);
}

static void append_point(fz_context *ctx, fz_buffer *text, fz_point point)
{
    fz_append_printf(ctx, text, " %g %g", isfinite(point.x) ? point.x : 0, isfinite(point.y) ? point.y : 0);
}

// The lines an annotation consists of; for text markup the corners of each marked line.
static void append_lines(fz_context *ctx, fz_buffer *text, pdf_annot *annot)
{
    int i, k, count;
    switch (pdf_annot_type(ctx, annot))
    {
    case PDF_ANNOT_HIGHLIGHT:
    case PDF_ANNOT_UNDERLINE:
    case PDF_ANNOT_STRIKE_OUT:
    case PDF_ANNOT_SQUIGGLY:
        count = pdf_annot_quad_point_count(ctx, annot);
        fz_append_printf(ctx, text, " %d", count);
        for (i = 0; i < count; i++)
        {
            fz_rect box = fz_rect_from_quad(pdf_annot_quad_point(ctx, annot, i));
            fz_append_string(ctx, text, " 2");
            append_point(ctx, text, fz_make_point(box.x0, box.y0));
            append_point(ctx, text, fz_make_point(box.x1, box.y1));
        }
        break;
    case PDF_ANNOT_INK:
        count = pdf_annot_ink_list_count(ctx, annot);
        fz_append_printf(ctx, text, " %d", count);
        for (i = 0; i < count; i++)
        {
            int points = pdf_annot_ink_list_stroke_count(ctx, annot, i);
            fz_append_printf(ctx, text, " %d", points);
            for (k = 0; k < points; k++)
                append_point(ctx, text, pdf_annot_ink_list_stroke_vertex(ctx, annot, i, k));
        }
        break;
    case PDF_ANNOT_LINE:
    {
        fz_point a, b;
        pdf_annot_line(ctx, annot, &a, &b);
        fz_append_string(ctx, text, " 1 2");
        append_point(ctx, text, a);
        append_point(ctx, text, b);
        break;
    }
    default:
        fz_append_string(ctx, text, " 0");
        break;
    }
}

// Keeps to one line and leaves the separators to us.
static void append_text(fz_context *ctx, fz_buffer *text, const char *c)
{
    for (; *c; c++)
    {
        if (*c == '\r' && c[1] == '\n')
            continue;
        if (*c == '\r' || *c == '\n')
            fz_append_byte(ctx, text, TEXT_LINE_BREAK);
        else
            fz_append_byte(ctx, text, (unsigned char)*c >= ' ' ? *c : ' ');
    }
}

static void append_annotation(fz_context *ctx, fz_buffer *text, pdf_annot *annot)
{
    int kind = kind_of(pdf_annot_type(ctx, annot));
    int flags = pdf_annot_flags(ctx, annot);
    int id = pdf_to_num(ctx, pdf_annot_obj(ctx, annot));
    fz_rect area;
    if (flags & (PDF_ANNOT_IS_HIDDEN | PDF_ANNOT_IS_NO_VIEW))
        return;
    if (is_filled_square(ctx, annot))
        kind = PGL_FILLED_RECTANGLE;

    // One written straight into the page's list has no number to find it by again.
    if (id == 0 || (flags & (PDF_ANNOT_IS_READ_ONLY | PDF_ANNOT_IS_LOCKED)))
        kind = PGL_OTHER;
    area = kind == PGL_TEXT_BOX || kind == PGL_RECTANGLE || kind == PGL_FILLED_RECTANGLE ? pdf_annot_rect(ctx, annot) : pdf_bound_annot(ctx, annot);
    fz_append_printf(ctx, text, "%d %d %d %g", id, kind, read_color(ctx, annot), read_width(ctx, annot));
    append_point(ctx, text, fz_make_point(area.x0, area.y0));
    append_point(ctx, text, fz_make_point(area.x1, area.y1));
    if (kind == PGL_OTHER)
        fz_append_string(ctx, text, " 0");
    else
        append_lines(ctx, text, annot);
    fz_append_byte(ctx, text, ' ');
    append_text(ctx, text, pdf_dict_get_text_string(ctx, pdf_annot_obj(ctx, annot), PDF_NAME(T)));
    fz_append_byte(ctx, text, AUTHOR_END);
    append_text(ctx, text, pdf_annot_contents(ctx, annot));
    fz_append_byte(ctx, text, '\n');
}

pgl_status pgl_annotations(pgl_document *document, int page, char *buffer, size_t capacity, size_t *needed)
{
    fz_context *ctx = document->ctx;
    pdf_page *loaded = NULL;
    fz_buffer *text = NULL;
    fz_var(loaded);
    fz_var(text);
    fz_try(ctx)
    {
        text = fz_new_buffer(ctx, 256);
        // Listing the notes asks every page, and loading one costs far more than this look.
        if (pdf_dict_get(ctx, pdf_lookup_page_obj(ctx, document->pdf, page), PDF_NAME(Annots)))
        {
            pdf_annot *annot;
            loaded = pdf_load_page(ctx, document->pdf, page);
            for (annot = pdf_first_annot(ctx, loaded); annot; annot = pdf_next_annot(ctx, annot))
            {
                size_t before = text->len;
                fz_try(ctx)
                    append_annotation(ctx, text, annot);
                fz_catch(ctx)
                {
                    fz_ignore_error(ctx); // one broken annotation must not take the others with it
                    fz_resize_buffer(ctx, text, before);
                }
            }
        }
        pgl_copy_out(ctx, text, buffer, capacity, needed);
    }
    fz_always(ctx)
    {
        fz_drop_buffer(ctx, text);
        pdf_drop_page(ctx, loaded);
    }
    fz_catch(ctx)
        return pgl_caught(ctx);
    return PGL_OK;
}

static void write_quads(fz_context *ctx, pdf_annot *annot, const float *points, int count)
{
    int i;
    for (i = 0; i + 1 < count; i += 2, points += 4)
        pdf_add_annot_quad_point(ctx, annot, fz_quad_from_rect(fz_make_rect(points[0], points[1], points[2], points[3])));
}

// MuPDF draws pen strokes with round ends but lines with flat ones, which look cut off on a thick arrow.
static void round_ends(fz_context *ctx, pdf_annot *annot)
{
    static const char round[] = "1 J 1 j\n";
    pdf_obj *drawing = pdf_annot_ap(ctx, annot);
    fz_buffer *before = NULL, *after = NULL;
    if (!drawing)
        return;

    fz_var(before);
    fz_var(after);
    fz_try(ctx)
    {
        before = pdf_load_stream(ctx, drawing);
        if (before->len < sizeof round - 1 || memcmp(before->data, round, sizeof round - 1) != 0)
        {
            after = fz_new_buffer(ctx, before->len + sizeof round);
            fz_append_string(ctx, after, round);
            fz_append_buffer(ctx, after, before);
            pdf_update_stream(ctx, pdf_get_bound_document(ctx, drawing), drawing, after, 0);
        }
    }
    fz_always(ctx)
    {
        fz_drop_buffer(ctx, before);
        fz_drop_buffer(ctx, after);
    }
    fz_catch(ctx)
        fz_rethrow(ctx);
}

static void update(fz_context *ctx, pdf_annot *annot)
{
    pdf_update_annot(ctx, annot);
    if (pdf_annot_type(ctx, annot) == PDF_ANNOT_LINE)
        round_ends(ctx, annot);
}

static void fill(fz_context *ctx, pdf_annot *annot, const pgl_annotation *values, const float *points, const char *text)
{
    fz_rect box = values->point_count > 1 ? fz_make_rect(points[0], points[1], points[2], points[3]) : fz_empty_rect;
    int i;
    switch (values->kind)
    {
    case PGL_NOTE:
        pdf_set_annot_rect(ctx, annot, fz_make_rect(points[0], points[1], points[0] + NOTE_SIZE, points[1] + NOTE_SIZE));
        pdf_set_annot_popup(ctx, annot, fz_make_rect(points[0] + NOTE_SIZE, points[1], points[0] + NOTE_SIZE + 200, points[1] + 100));
        break;
    case PGL_PEN:
        pdf_add_annot_ink_list_stroke(ctx, annot);
        for (i = 0; i < values->point_count; i++)
            pdf_add_annot_ink_list_stroke_vertex(ctx, annot, fz_make_point(points[i * 2], points[i * 2 + 1]));
        break;
    case PGL_TEXT_BOX:
        pdf_set_annot_rect(ctx, annot, box);
        pdf_set_annot_default_appearance(ctx, annot, "Helv", values->width > 0 ? values->width : TEXT_BOX_FONT_SIZE, 0, NULL);
        break;
    case PGL_RECTANGLE:
        pdf_set_annot_rect(ctx, annot, box);
        break;
    case PGL_FILLED_RECTANGLE:
    {
        static const float black[3] = { 0 };
        pdf_set_annot_rect(ctx, annot, box);
        pdf_set_annot_interior_color(ctx, annot, 3, black); // makes it a filled one, which write_color then colours
        break;
    }
    case PGL_ARROW:
        pdf_set_annot_line(ctx, annot, fz_make_point(points[0], points[1]), fz_make_point(points[2], points[3]));
        pdf_set_annot_line_end_style(ctx, annot, PDF_ANNOT_LE_OPEN_ARROW);
        break;
    default:
        write_quads(ctx, annot, points, values->point_count);
        break;
    }

    if (values->kind == PGL_PEN || values->kind == PGL_RECTANGLE || values->kind == PGL_FILLED_RECTANGLE || values->kind == PGL_ARROW)
        pdf_set_annot_border_width(ctx, annot, values->width);
    write_color(ctx, annot, values->color);
    if (*text)
        pdf_set_annot_contents(ctx, annot, text);
}

pgl_status pgl_add_annotation(pgl_document *document, int page, const pgl_annotation *values, const float *points, const char *text, const char *author)
{
    fz_context *ctx = document->ctx;
    pdf_page *loaded = NULL;
    pdf_annot *annot = NULL;
    if (values->point_count < (values->kind == PGL_NOTE ? 1 : 2))
        return pgl_fail("too few points");

    fz_var(loaded);
    fz_var(annot);
    fz_try(ctx)
    {
        pgl_forget_pages(document);
        loaded = pdf_load_page(ctx, document->pdf, page);
        annot = pdf_create_annot(ctx, loaded, type_of(ctx, values->kind));
        fill(ctx, annot, values, points, text);
        if (*author)
            pdf_set_annot_author(ctx, annot, author);
        update(ctx, annot);
    }
    fz_always(ctx)
    {
        pdf_drop_annot(ctx, annot);
        pdf_drop_page(ctx, loaded);
    }
    fz_catch(ctx)
        return pgl_caught(ctx);
    return PGL_OK;
}

typedef struct
{
    int color;         // -1: unchanged
    float width;       // 0: unchanged
    const char *text;  // NULL: unchanged
    const float *area; // NULL: unchanged
    float dx, dy;
    int remove;
} change;

static void transform_strokes(fz_context *ctx, pdf_annot *annot, fz_matrix matrix)
{
    int strokes = pdf_annot_ink_list_count(ctx, annot), total = 0, i, k, next = 0;
    int *counts = NULL;
    fz_point *points = NULL;
    fz_var(counts);
    fz_var(points);
    fz_try(ctx)
    {
        counts = fz_malloc_array(ctx, strokes, int);
        for (i = 0; i < strokes; i++)
            total += counts[i] = pdf_annot_ink_list_stroke_count(ctx, annot, i);
        points = fz_malloc_array(ctx, total, fz_point);
        for (i = 0; i < strokes; i++)
            for (k = 0; k < counts[i]; k++)
                points[next++] = fz_transform_point(pdf_annot_ink_list_stroke_vertex(ctx, annot, i, k), matrix);
        pdf_set_annot_ink_list(ctx, annot, strokes, counts, points);
    }
    fz_always(ctx)
    {
        fz_free(ctx, counts);
        fz_free(ctx, points);
    }
    fz_catch(ctx)
        fz_rethrow(ctx);
}

static void move(fz_context *ctx, pdf_annot *annot, float dx, float dy)
{
    fz_matrix shift = fz_translate(dx, dy);
    switch (pdf_annot_type(ctx, annot))
    {
    case PDF_ANNOT_LINE:
    {
        fz_point a, b;
        pdf_annot_line(ctx, annot, &a, &b);
        pdf_set_annot_line(ctx, annot, fz_transform_point(a, shift), fz_transform_point(b, shift));
        break;
    }
    case PDF_ANNOT_INK:
        transform_strokes(ctx, annot, shift);
        break;
    default:
        pdf_set_annot_rect(ctx, annot, fz_transform_rect(pdf_annot_rect(ctx, annot), shift));
        break;
    }
}

static fz_rect stroke_bounds(fz_context *ctx, pdf_annot *annot)
{
    fz_rect bounds = fz_empty_rect;
    int i, k, strokes = pdf_annot_ink_list_count(ctx, annot), started = 0;
    for (i = 0; i < strokes; i++)
        for (k = 0; k < pdf_annot_ink_list_stroke_count(ctx, annot, i); k++)
        {
            fz_point point = pdf_annot_ink_list_stroke_vertex(ctx, annot, i, k);
            if (!started++)
                bounds = fz_make_rect(point.x, point.y, point.x, point.y);
            bounds = fz_include_point_in_rect(bounds, point);
        }
    return bounds;
}

static float ratio(float from, float to)
{
    return from > 0.01f ? fz_max(to, 0.01f) / from : 1;
}

// For an arrow the area goes from its start to its end.
static void resize(fz_context *ctx, pdf_annot *annot, const float *area)
{
    fz_rect to = fz_make_rect(area[0], area[1], area[2], area[3]);
    switch (pdf_annot_type(ctx, annot))
    {
    case PDF_ANNOT_LINE:
        pdf_set_annot_line(ctx, annot, fz_make_point(area[0], area[1]), fz_make_point(area[2], area[3]));
        break;
    case PDF_ANNOT_INK:
    {
        // The room for the drawn width stays the same, so only what is inside it is stretched.
        fz_rect outer = pdf_bound_annot(ctx, annot), from = stroke_bounds(ctx, annot);
        float x = to.x0 + from.x0 - outer.x0, y = to.y0 + from.y0 - outer.y0;
        fz_matrix matrix = fz_pre_scale(fz_translate(x, y),
            ratio(from.x1 - from.x0, to.x1 + from.x1 - outer.x1 - x),
            ratio(from.y1 - from.y0, to.y1 + from.y1 - outer.y1 - y));
        transform_strokes(ctx, annot, fz_pre_translate(matrix, -from.x0, -from.y0));
        break;
    }
    default:
        pdf_set_annot_rect(ctx, annot, to);
        break;
    }
}

static pgl_status apply(pgl_document *document, int page, int id, const change *values)
{
    fz_context *ctx = document->ctx;
    pdf_page *loaded = NULL;
    fz_var(loaded);
    fz_try(ctx)
    {
        pdf_annot *annot;
        pgl_forget_pages(document);
        loaded = pdf_load_page(ctx, document->pdf, page);
        annot = pdf_first_annot(ctx, loaded);
        while (annot && pdf_to_num(ctx, pdf_annot_obj(ctx, annot)) != id)
            annot = pdf_next_annot(ctx, annot);
        if (!annot)
            fz_throw(ctx, FZ_ERROR_ARGUMENT, "the annotation is gone");

        if (values->remove)
            pdf_delete_annot(ctx, loaded, annot);
        else
        {
            if (values->color >= 0)
                write_color(ctx, annot, values->color);
            if (values->width > 0)
                write_width(ctx, annot, values->width);
            if (values->text)
                pdf_set_annot_contents(ctx, annot, values->text);
            if (values->area)
                resize(ctx, annot, values->area);
            if (values->dx != 0 || values->dy != 0)
                move(ctx, annot, values->dx, values->dy);
            update(ctx, annot);
        }
    }
    fz_always(ctx)
        pdf_drop_page(ctx, loaded);
    fz_catch(ctx)
        return pgl_caught(ctx);
    return PGL_OK;
}

pgl_status pgl_change_annotation(pgl_document *document, int page, int id, int color, float width, const char *text, const float *area)
{
    change values = { 0 };
    values.color = color;
    values.width = width;
    values.text = text;
    values.area = area;
    return apply(document, page, id, &values);
}

pgl_status pgl_move_annotation(pgl_document *document, int page, int id, float dx, float dy)
{
    change values = { 0 };
    values.color = -1;
    values.dx = dx;
    values.dy = dy;
    return apply(document, page, id, &values);
}

pgl_status pgl_delete_annotation(pgl_document *document, int page, int id)
{
    change values = { 0 };
    values.remove = 1;
    return apply(document, page, id, &values);
}

pgl_status pgl_begin_edit(pgl_document *document, int first_page, int last_page)
{
    fz_context *ctx = document->ctx;
    fz_try(ctx)
    {
        char name[32];
        fz_snprintf(name, sizeof name, "%d %d", first_page, last_page);
        pdf_enable_journal(ctx, document->pdf);
        pdf_begin_operation(ctx, document->pdf, name);
    }
    fz_catch(ctx)
        return pgl_caught(ctx);
    return PGL_OK;
}

pgl_status pgl_end_edit(pgl_document *document, int keep)
{
    fz_context *ctx = document->ctx;
    fz_try(ctx)
    {
        if (keep)
            pdf_end_operation(ctx, document->pdf);
        else
        {
            pgl_forget_pages(document);
            pdf_abandon_operation(ctx, document->pdf);
        }
    }
    fz_catch(ctx)
        return pgl_caught(ctx);
    return PGL_OK;
}

pgl_status pgl_edit_state(pgl_document *document, int *can_undo, int *can_redo)
{
    fz_context *ctx = document->ctx;
    fz_try(ctx)
    {
        *can_undo = pdf_can_undo(ctx, document->pdf);
        *can_redo = pdf_can_redo(ctx, document->pdf);
    }
    fz_catch(ctx)
        return pgl_caught(ctx);
    return PGL_OK;
}

pgl_status pgl_undo(pgl_document *document, int redo, int *first_page, int *last_page)
{
    fz_context *ctx = document->ctx;
    *first_page = *last_page = -1;
    fz_try(ctx)
    {
        int steps, step = pdf_undoredo_state(ctx, document->pdf, &steps);
        if (redo ? step < steps : step > 0)
        {
            const char *name = pdf_undoredo_step(ctx, document->pdf, redo ? step : step - 1);
            if (name)
                sscanf_s(name, "%d %d", first_page, last_page);
            pgl_forget_pages(document);
            if (redo)
                pdf_redo(ctx, document->pdf);
            else
                pdf_undo(ctx, document->pdf);
        }
    }
    fz_catch(ctx)
        return pgl_caught(ctx);
    return PGL_OK;
}