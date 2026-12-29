#include "internal.h"
#include "pagelet_mupdf.h"

// What dark pages turn white and black into; keep in step with DarkPaper in Viewer/Palette.cs.
static const int dark_paper[] = { 0x24, 0x1E, 0x1E }; // BGR
static const int dark_ink[] = { 0xEB, 0xE6, 0xE6 };

// Images that together cover this much of a page are the page: a scan.
#define SCAN_COVERAGE 0.9f

typedef struct
{
    fz_device super;
    fz_rect page;
    float area;
} measure_device;

static void measure_image(fz_context *ctx, fz_device *device, fz_image *image, fz_matrix ctm, float alpha, fz_color_params params)
{
    measure_device *measure = (measure_device *)device;
    fz_rect box = fz_intersect_rect(fz_transform_rect(fz_unit_rect, ctm), measure->page);
    (void)ctx, (void)image, (void)alpha, (void)params;
    if (!fz_is_empty_rect(box))
        measure->area += (box.x1 - box.x0) * (box.y1 - box.y0);
}

static pgl_pictures find_pictures(fz_context *ctx, fz_display_list *list, fz_cookie *cookie)
{
    fz_rect page = fz_bound_display_list(ctx, list);
    measure_device *measure = fz_new_derived_device(ctx, measure_device);
    float area = 0;
    measure->super.fill_image = measure_image;
    measure->page = page;
    fz_try(ctx)
    {
        fz_run_display_list(ctx, list, &measure->super, fz_identity, fz_infinite_rect, cookie);
        fz_close_device(ctx, &measure->super);
        area = measure->area;
    }
    fz_always(ctx)
        fz_drop_device(ctx, &measure->super);
    fz_catch(ctx)
        fz_rethrow(ctx);

    if (area == 0)
        return PGL_NO_PICTURES;
    return area >= SCAN_COVERAGE * (page.x1 - page.x0) * (page.y1 - page.y0) ? PGL_SCAN : PGL_PICTURES;
}

void pgl_forget_pages(pgl_document *document)
{
    int i;
    for (i = 0; i < PGL_PARSED_PAGES; i++)
    {
        fz_drop_display_list(document->ctx, document->parsed[i].list);
        document->parsed[i].list = NULL;
    }
}

const pgl_parsed_page *pgl_find_parsed(const pgl_document *document, int page)
{
    int i;
    for (i = 0; i < PGL_PARSED_PAGES; i++)
    {
        if (document->parsed[i].list && document->parsed[i].page == page)
            return &document->parsed[i];
    }
    return NULL;
}

// Zooming, scrolling and the tiles of a large page draw the same pages again; parsing them once makes those cheap.
// NULL when cancelled.
static const pgl_parsed_page *parse_page(pgl_document *document, int page)
{
    fz_context *ctx = document->ctx;
    pdf_page *loaded = NULL;
    fz_display_list *list = NULL;
    fz_device *device = NULL;
    pgl_parsed_page *parsed = NULL;
    const pgl_parsed_page *known = pgl_find_parsed(document, page);

    if (known)
        return known;

    fz_var(loaded);
    fz_var(list);
    fz_var(device);
    fz_var(parsed);
    fz_try(ctx)
    {
        pgl_pictures pictures;
        loaded = pdf_load_page(ctx, document->pdf, page);
        list = fz_new_display_list(ctx, pdf_bound_page(ctx, loaded, FZ_CROP_BOX));
        device = fz_new_list_device(ctx, list);
        pdf_run_page(ctx, loaded, device, fz_identity, &document->cookie);
        fz_close_device(ctx, device);
        pictures = find_pictures(ctx, list, &document->cookie);
        if (!document->cookie.abort) // a cancelled list is missing the rest of the page
        {
            parsed = &document->parsed[document->parsed_next];
            document->parsed_next = (document->parsed_next + 1) % PGL_PARSED_PAGES;
            fz_drop_display_list(ctx, parsed->list);
            parsed->list = fz_keep_display_list(ctx, list);
            parsed->page = page;
            parsed->pictures = pictures;
        }
    }
    fz_always(ctx)
    {
        fz_drop_device(ctx, device);
        fz_drop_display_list(ctx, list);
        pdf_drop_page(ctx, loaded);
    }
    fz_catch(ctx)
        fz_rethrow(ctx);
    return parsed;
}

// Draws only where pictures are, as white on black, honouring every clip. Dark pages leave those pixels alone.
typedef struct
{
    fz_device super;
    fz_device *target;
    fz_path *unit;
    int in_mask; // pictures that only shape a soft mask are not visible themselves
} picture_device;

static const float white[] = { 1 };

static void picture_fill_image(fz_context *ctx, fz_device *device, fz_image *image, fz_matrix ctm, float alpha, fz_color_params params)
{
    picture_device *pictures = (picture_device *)device;
    if (pictures->in_mask)
        return;
    if (image->mask)
        fz_clip_image_mask(ctx, pictures->target, image->mask, ctm, fz_infinite_rect);
    fz_fill_path(ctx, pictures->target, pictures->unit, 0, ctm, fz_device_gray(ctx), white, alpha, params);
    if (image->mask)
        fz_pop_clip(ctx, pictures->target);
}

static void picture_clip_path(fz_context *ctx, fz_device *device, const fz_path *path, int even_odd, fz_matrix ctm, fz_rect scissor)
{
    fz_clip_path(ctx, ((picture_device *)device)->target, path, even_odd, ctm, scissor);
}

static void picture_clip_stroke_path(fz_context *ctx, fz_device *device, const fz_path *path, const fz_stroke_state *stroke, fz_matrix ctm, fz_rect scissor)
{
    fz_clip_stroke_path(ctx, ((picture_device *)device)->target, path, stroke, ctm, scissor);
}

static void picture_clip_text(fz_context *ctx, fz_device *device, const fz_text *text, fz_matrix ctm, fz_rect scissor)
{
    fz_clip_text(ctx, ((picture_device *)device)->target, text, ctm, scissor);
}

static void picture_clip_stroke_text(fz_context *ctx, fz_device *device, const fz_text *text, const fz_stroke_state *stroke, fz_matrix ctm, fz_rect scissor)
{
    fz_clip_stroke_text(ctx, ((picture_device *)device)->target, text, stroke, ctm, scissor);
}

static void picture_clip_image_mask(fz_context *ctx, fz_device *device, fz_image *image, fz_matrix ctm, fz_rect scissor)
{
    fz_clip_image_mask(ctx, ((picture_device *)device)->target, image, ctm, scissor);
}

static void picture_pop_clip(fz_context *ctx, fz_device *device)
{
    fz_pop_clip(ctx, ((picture_device *)device)->target);
}

static void picture_begin_mask(fz_context *ctx, fz_device *device, fz_rect area, int luminosity, fz_colorspace *space, const float *backdrop, fz_color_params params)
{
    (void)ctx, (void)area, (void)luminosity, (void)space, (void)backdrop, (void)params;
    ((picture_device *)device)->in_mask++;
}

// A soft mask ends as a clip, which the page pops later; an unrestricted one keeps the two in balance.
static void picture_end_mask(fz_context *ctx, fz_device *device, fz_function *function)
{
    fz_path *everything = fz_new_path(ctx);
    (void)function;
    ((picture_device *)device)->in_mask--;
    fz_try(ctx)
    {
        fz_rectto(ctx, everything, -1e6f, -1e6f, 1e6f, 1e6f);
        fz_clip_path(ctx, ((picture_device *)device)->target, everything, 0, fz_identity, fz_infinite_rect);
    }
    fz_always(ctx)
        fz_drop_path(ctx, everything);
    fz_catch(ctx)
        fz_rethrow(ctx);
}

static fz_pixmap *picture_mask(pgl_document *document, fz_display_list *list, fz_matrix transform, fz_irect area)
{
    fz_context *ctx = document->ctx;
    fz_pixmap *mask = NULL;
    fz_device *target = NULL;
    fz_path *unit = NULL;
    picture_device *pictures = NULL;
    fz_var(mask);
    fz_var(target);
    fz_var(unit);
    fz_var(pictures);
    fz_try(ctx)
    {
        mask = fz_new_pixmap_with_bbox(ctx, fz_device_gray(ctx), area, NULL, 0);
        fz_clear_pixmap_with_value(ctx, mask, 0);
        target = fz_new_draw_device(ctx, fz_identity, mask);
        unit = fz_new_path(ctx);
        fz_rectto(ctx, unit, 0, 0, 1, 1);

        pictures = fz_new_derived_device(ctx, picture_device);
        pictures->super.fill_image = picture_fill_image;
        pictures->super.clip_path = picture_clip_path;
        pictures->super.clip_stroke_path = picture_clip_stroke_path;
        pictures->super.clip_text = picture_clip_text;
        pictures->super.clip_stroke_text = picture_clip_stroke_text;
        pictures->super.clip_image_mask = picture_clip_image_mask;
        pictures->super.pop_clip = picture_pop_clip;
        pictures->super.begin_mask = picture_begin_mask;
        pictures->super.end_mask = picture_end_mask;
        pictures->target = target;
        pictures->unit = unit;

        fz_run_display_list(ctx, list, &pictures->super, transform, fz_rect_from_irect(area), &document->cookie);
        fz_close_device(ctx, &pictures->super);
        fz_close_device(ctx, target);
    }
    fz_always(ctx)
    {
        fz_drop_device(ctx, pictures ? &pictures->super : NULL);
        fz_drop_path(ctx, unit);
        fz_drop_device(ctx, target);
    }
    fz_catch(ctx)
    {
        fz_drop_pixmap(ctx, mask);
        fz_rethrow(ctx);
    }
    return mask;
}

// Flips lightness and keeps the hue, then fits the result between the dark paper and ink colours.
static void darken(unsigned char *pixels, const unsigned char *keep, size_t count)
{
    size_t i;
    for (i = 0; i < count; i++, pixels += 4)
    {
        int b = pixels[0], g = pixels[1], r = pixels[2], channel;
        int shift = 255 - fz_maxi(b, fz_maxi(g, r)) - fz_mini(b, fz_mini(g, r));
        int kept = keep ? keep[i] : 0;
        if (kept == 255)
            continue;
        for (channel = 0; channel < 3; channel++)
        {
            int flipped = dark_paper[channel] + (pixels[channel] + shift) * (dark_ink[channel] - dark_paper[channel]) / 255;
            pixels[channel] = (unsigned char)((flipped * (255 - kept) + pixels[channel] * kept) / 255);
        }
    }
}

void pgl_cancel_render(pgl_document *document, int cancel)
{
    document->cookie.abort = cancel;
}

pgl_status pgl_render(pgl_document *document, const pgl_view *view, unsigned char *pixels)
{
    fz_context *ctx = document->ctx;
    fz_pixmap *pixmap = NULL;
    fz_pixmap *mask = NULL;
    fz_device *device = NULL;

    if (view->width <= 0 || view->height <= 0)
        return pgl_fail("empty target");

    fz_var(pixmap);
    fz_var(mask);
    fz_var(device);
    fz_try(ctx)
    {
        const pgl_parsed_page *parsed = parse_page(document, view->page);
        if (parsed)
        {
            fz_matrix transform = fz_pre_rotate(fz_scale(view->scale, view->scale), (float)view->rotation);
            fz_rect bounds = fz_transform_rect(fz_bound_display_list(ctx, parsed->list), transform);
            fz_irect area = fz_make_irect(0, 0, view->width, view->height);
            transform = fz_concat(transform, fz_translate(-bounds.x0 - view->x, -bounds.y0 - view->y));

            // Alpha only fills the fourth byte: the page is opaque white underneath.
            pixmap = fz_new_pixmap_with_data(ctx, fz_device_bgr(ctx), view->width, view->height, NULL, 1, view->width * 4, pixels);
            fz_clear_pixmap_with_value(ctx, pixmap, 0xFF);
            device = fz_new_draw_device(ctx, fz_identity, pixmap);
            fz_run_display_list(ctx, parsed->list, device, transform, fz_rect_from_irect(area), &document->cookie);
            fz_close_device(ctx, device);

            if (view->dark && !document->cookie.abort)
            {
                if (parsed->pictures == PGL_PICTURES)
                    mask = picture_mask(document, parsed->list, transform, area);
                darken(pixels, mask ? fz_pixmap_samples(ctx, mask) : NULL, (size_t)view->width * view->height);
            }
        }
    }
    fz_always(ctx)
    {
        fz_drop_device(ctx, device);
        fz_drop_pixmap(ctx, mask);
        fz_drop_pixmap(ctx, pixmap);
    }
    fz_catch(ctx)
        return document->cookie.abort ? PGL_CANCELLED : pgl_caught(ctx);
    return document->cookie.abort ? PGL_CANCELLED : PGL_OK;
}