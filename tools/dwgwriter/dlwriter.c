/* Draftline 2D DWG writer: builds a DWG (R2000) from a simple tab-separated
 * script using the LibreDWG add API. Compiled to WebAssembly in CI
 * (.github/workflows/dwgwriter.yml). GPL-3.0, like LibreDWG.
 *
 * Script lines (fields separated by TAB, numbers in drawing units, angles in
 * degrees):
 *   LT   name  description  dash1 dash2 ...      linetype (dash<0 = gap)
 *   LA   name  aci  on  frozen  locked  plot  lw100  ltype
 *   P    layer aci  lw100  ltype                  current properties
 *                                                 (aci 256 = ByLayer, lw100 -1 = ByLayer)
 *   BLK  name  bx by                              start a block definition
 *   EBLK                                          end it, back to model space
 *   LINE x1 y1 x2 y2
 *   CIRC cx cy r
 *   ARC  cx cy r a0 a1
 *   PNT  x y
 *   TEXT x y h rot text
 *   MTXT x y width h text                         (\P = new line)
 *   PL   closed n x y bulge ...                   lightweight polyline
 *   ELL  cx cy mx my ratio
 *   SPL  n x y ...                                fit points
 *   XL   x y dx dy        RAY x y dx dy
 *   SOLH n x y ...                                solid hatch from one loop
 *   INS  x y sx sy rot name
 *   ATTR x y h tag value [flags]                  attribute on the last INS (flags: 1 invisible)
 *   ATTD x y h tag prompt default [flags]         attribute definition (1 invisible, 2 constant)
 */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <math.h>
#include <emscripten.h>
#include "dwg.h"
#include "dwg_api.h"

#define MAXF 4096
static Dwg_Data *dwg;
static Dwg_Object_BLOCK_HEADER *ms, *hdr;
static char cur_layer[256] = "0", cur_ltype[256] = "";
static int cur_aci = 256, cur_lw = -1;
static Dwg_Entity_INSERT *last_ins;

static double D (char **f, int i) { return f[i] ? atof (f[i]) : 0.0; }
static double R (double deg) { return deg * M_PI / 180.0; }

static void props (void *ent)
{
  Dwg_Object_Entity *ce;
  BITCODE_H h;
  if (!ent)
    return;
  ce = *(Dwg_Object_Entity **)ent; /* every entity struct starts with parent */
  if (!ce)
    return;
  h = dwg_find_tablehandle (dwg, cur_layer, "LAYER");
  if (h)
    ce->layer = h;
  ce->color.index = cur_aci;
  ce->color.method = 0;
  ce->linewt = cur_lw < 0 ? 29 : dxf_revcvt_lweight (cur_lw); /* 29 = ByLayer */
  if (cur_ltype[0])
    dwg_ent_set_ltype ((dwg_obj_ent *)ce, cur_ltype);
}

static int split (char *s, char **f)
{
  int n = 0;
  f[n++] = s;
  for (; *s && n < MAXF; s++)
    if (*s == '\t')
      {
        *s = 0;
        f[n++] = s + 1;
      }
  f[n] = NULL;
  return n;
}

static void line_cmd (char *ln)
{
  static char *f[MAXF + 1];
  int n = split (ln, f);
  const char *c = f[0];
  dwg_point_3d a = { 0 }, b = { 0 }, z = { 0, 0, 1 };
  void *e = NULL;
  if (!strcmp (c, "LT") && n >= 2)
    {
      Dwg_Object_LTYPE *lt;
      int k, nd = n - 3;
      double len = 0;
      if (dwg_find_tablehandle (dwg, f[1], "LTYPE"))
        return;
      lt = dwg_add_LTYPE (dwg, f[1]);
      if (!lt)
        return;
      if (n > 2)
        lt->description = (BITCODE_TV)dwg_add_u8_input (dwg, f[2]);
      lt->alignment = 'A';
      if (nd > 0)
        {
          lt->dashes = (Dwg_LTYPE_dash *)calloc (nd, sizeof (Dwg_LTYPE_dash));
          for (k = 0; k < nd; k++)
            {
              lt->dashes[k].parent = lt;
              lt->dashes[k].length = D (f, 3 + k);
              lt->dashes[k].scale = 1.0;
              len += fabs (lt->dashes[k].length);
            }
          lt->numdashes = nd;
          lt->pattern_len = len;
        }
    }
  else if (!strcmp (c, "LA") && n >= 9)
    {
      Dwg_Object_LAYER *la;
      int aci = atoi (f[2]);
      if (!strcmp (f[1], "0"))
        {
          BITCODE_H h = dwg_find_tablehandle (dwg, "0", "LAYER");
          la = h && h->obj ? h->obj->tio.object->tio.LAYER : NULL;
        }
      else
        la = dwg_add_LAYER (dwg, f[1]);
      if (!la)
        return;
      la->color.index = atoi (f[3]) ? aci : -aci;
      la->off = !atoi (f[3]);
      la->frozen = atoi (f[4]) != 0;
      la->locked = atoi (f[5]) != 0;
      la->plotflag = atoi (f[6]) != 0;
      la->linewt = dxf_revcvt_lweight (atoi (f[7]));
      la->flag0 = (la->frozen ? 1 : 0) | (la->off ? 2 : 0) | (la->locked ? 8 : 0)
                  | (la->plotflag ? 16 : 0) | ((la->linewt & 0x1f) << 5);
      if (f[8][0])
        {
          BITCODE_H h = dwg_find_tablehandle (dwg, f[8], "LTYPE");
          if (h)
            la->ltype = h;
        }
    }
  else if (!strcmp (c, "P") && n >= 5)
    {
      strncpy (cur_layer, f[1], 255);
      cur_aci = atoi (f[2]);
      cur_lw = atoi (f[3]);
      strncpy (cur_ltype, f[4], 255);
    }
  else if (!strcmp (c, "BLK") && n >= 4)
    {
      hdr = dwg_add_BLOCK_HEADER (dwg, f[1]);
      if (!hdr)
        {
          hdr = ms;
          return;
        }
      hdr->base_pt.x = D (f, 2);
      hdr->base_pt.y = D (f, 3);
      dwg_add_BLOCK (hdr, f[1]);
    }
  else if (!strcmp (c, "EBLK"))
    {
      if (hdr != ms)
        dwg_add_ENDBLK (hdr);
      hdr = ms;
    }
  else if (!strcmp (c, "LINE") && n >= 5)
    {
      a.x = D (f, 1); a.y = D (f, 2); b.x = D (f, 3); b.y = D (f, 4);
      e = dwg_add_LINE (hdr, &a, &b);
    }
  else if (!strcmp (c, "CIRC") && n >= 4)
    {
      a.x = D (f, 1); a.y = D (f, 2);
      e = dwg_add_CIRCLE (hdr, &a, D (f, 3));
    }
  else if (!strcmp (c, "ARC") && n >= 6)
    {
      a.x = D (f, 1); a.y = D (f, 2);
      e = dwg_add_ARC (hdr, &a, D (f, 3), R (D (f, 4)), R (D (f, 5)));
    }
  else if (!strcmp (c, "PNT") && n >= 3)
    {
      a.x = D (f, 1); a.y = D (f, 2);
      e = dwg_add_POINT (hdr, &a);
    }
  else if (!strcmp (c, "TEXT") && n >= 6)
    {
      Dwg_Entity_TEXT *t;
      a.x = D (f, 1); a.y = D (f, 2);
      t = dwg_add_TEXT (hdr, f[5], &a, D (f, 3));
      if (t)
        t->rotation = R (D (f, 4));
      e = t;
    }
  else if (!strcmp (c, "MTXT") && n >= 6)
    {
      Dwg_Entity_MTEXT *t;
      a.x = D (f, 1); a.y = D (f, 2);
      t = dwg_add_MTEXT (hdr, &a, D (f, 3), f[5]);
      if (t)
        t->text_height = D (f, 4);
      e = t;
    }
  else if (!strcmp (c, "PL") && n >= 3)
    {
      int closed = atoi (f[1]), np = atoi (f[2]), k, hasb = 0;
      dwg_point_2d *p;
      Dwg_Entity_LWPOLYLINE *pl;
      if (np < 2 || n < 3 + np * 3)
        return;
      p = (dwg_point_2d *)calloc (np, sizeof (dwg_point_2d));
      for (k = 0; k < np; k++)
        {
          p[k].x = D (f, 3 + k * 3);
          p[k].y = D (f, 4 + k * 3);
          if (D (f, 5 + k * 3) != 0.0)
            hasb = 1;
        }
      pl = dwg_add_LWPOLYLINE (hdr, np, p);
      free (p);
      if (pl)
        {
          if (closed)
            pl->flag |= 512;
          if (hasb)
            {
              pl->bulges = (BITCODE_BD *)calloc (np, sizeof (BITCODE_BD));
              for (k = 0; k < np; k++)
                pl->bulges[k] = D (f, 5 + k * 3);
              pl->num_bulges = np;
              pl->flag |= 16;
            }
        }
      e = pl;
    }
  else if (!strcmp (c, "ELL") && n >= 6)
    {
      Dwg_Entity_ELLIPSE *el;
      double mx = D (f, 3), my = D (f, 4);
      a.x = D (f, 1); a.y = D (f, 2);
      el = dwg_add_ELLIPSE (hdr, &a, sqrt (mx * mx + my * my), D (f, 5));
      if (el)
        {
          el->sm_axis.x = mx;
          el->sm_axis.y = my;
          el->sm_axis.z = 0;
        }
      e = el;
    }
  else if (!strcmp (c, "SPL") && n >= 2)
    {
      int np = atoi (f[1]), k;
      dwg_point_3d *p, t0 = { 0 }, t1 = { 0 };
      if (np < 2 || n < 2 + np * 2)
        return;
      p = (dwg_point_3d *)calloc (np, sizeof (dwg_point_3d));
      for (k = 0; k < np; k++)
        {
          p[k].x = D (f, 2 + k * 2);
          p[k].y = D (f, 3 + k * 2);
        }
      e = dwg_add_SPLINE (hdr, np, p, &t0, &t1);
      free (p);
    }
  else if ((!strcmp (c, "XL") || !strcmp (c, "RAY")) && n >= 5)
    {
      a.x = D (f, 1); a.y = D (f, 2); b.x = D (f, 3); b.y = D (f, 4);
      e = c[0] == 'X' ? (void *)dwg_add_XLINE (hdr, &a, &b)
                      : (void *)dwg_add_RAY (hdr, &a, &b);
    }
  else if (!strcmp (c, "SOLH") && n >= 2)
    {
      /* boundary polyline + associative solid hatch, both on the current layer */
      int np = atoi (f[1]), k, err = 0;
      dwg_point_2d *p;
      Dwg_Entity_LWPOLYLINE *pl;
      const Dwg_Object *objs[1];
      if (np < 3 || n < 2 + np * 2)
        return;
      p = (dwg_point_2d *)calloc (np, sizeof (dwg_point_2d));
      for (k = 0; k < np; k++)
        {
          p[k].x = D (f, 2 + k * 2);
          p[k].y = D (f, 3 + k * 2);
        }
      pl = dwg_add_LWPOLYLINE (hdr, np, p);
      free (p);
      if (!pl)
        return;
      pl->flag |= 512;
      props (pl);
      objs[0] = dwg_obj_generic_to_object (pl, &err);
      if (err || !objs[0])
        return;
      e = dwg_add_HATCH (hdr, 1, "SOLID", false, 1, objs);
      if (e)
        ((Dwg_Entity_HATCH *)e)->is_solid_fill = 1;
    }
  else if (!strcmp (c, "INS") && n >= 7)
    {
      a.x = D (f, 1); a.y = D (f, 2);
      last_ins = dwg_add_INSERT (hdr, &a, f[6], D (f, 3), D (f, 4), 1.0, R (D (f, 5)));
      e = last_ins;
    }
  else if (!strcmp (c, "ATTR") && n >= 6 && last_ins)
    {
      a.x = D (f, 1); a.y = D (f, 2);
      e = dwg_add_ATTRIB (last_ins, D (f, 3), 0, &a, f[4], f[5]);
      if (e && n >= 7)
        ((Dwg_Entity_ATTRIB *)e)->flags = (BITCODE_RC)atoi (f[6]);
    }
  else if (!strcmp (c, "ATTD") && n >= 7)
    {
      a.x = D (f, 1); a.y = D (f, 2);
      e = dwg_add_ATTDEF (hdr, D (f, 3), 0, f[5], &a, f[4], f[6]);
      if (e && n >= 8)
        ((Dwg_Entity_ATTDEF *)e)->flags = (BITCODE_RC)atoi (f[7]);
    }
  (void)z;
  if (e)
    props (e);
}

/* Reads the script at `in`, writes an R2000 DWG at `out`. Returns 0 on
 * success, else the LibreDWG error bits (or -1). */
EMSCRIPTEN_KEEPALIVE int dl_write_dwg (const char *in, const char *out)
{
  FILE *fp = fopen (in, "rb");
  char *buf, *p, *nl;
  long sz;
  int err;
  if (!fp)
    return -1;
  fseek (fp, 0, SEEK_END);
  sz = ftell (fp);
  fseek (fp, 0, SEEK_SET);
  buf = (char *)malloc (sz + 1);
  if (!buf || fread (buf, 1, sz, fp) != (size_t)sz)
    {
      fclose (fp);
      free (buf);
      return -1;
    }
  buf[sz] = 0;
  fclose (fp);

  dwg = (Dwg_Data *)calloc (1, sizeof (Dwg_Data));
  dwg->header.version = R_2000;
  dwg->header.from_version = R_2000;
  if (dwg_add_Document (dwg, 0) != 0)
    {
      free (buf);
      return -1;
    }
  {
    Dwg_Object *mso = dwg_model_space_object (dwg);
    ms = hdr = mso ? mso->tio.object->tio.BLOCK_HEADER : NULL;
  }
  if (!ms)
    {
      free (buf);
      return -1;
    }
  strcpy (cur_layer, "0");
  cur_aci = 256;
  cur_lw = -1;
  cur_ltype[0] = 0;
  last_ins = NULL;
  for (p = buf; p && *p; p = nl)
    {
      nl = strchr (p, '\n');
      if (nl)
        *nl++ = 0;
      if (*p && *p != '#')
        line_cmd (p);
    }
  free (buf);
  err = dwg_write_file (out, dwg);
  dwg_free (dwg);
  free (dwg);
  dwg = NULL;
  return err;
}

/* For testing: reads a DWG and returns the number of objects, or -1. */
EMSCRIPTEN_KEEPALIVE int dl_count_dwg (const char *in)
{
  Dwg_Data d;
  int n;
  memset (&d, 0, sizeof d);
  if (dwg_read_file (in, &d) >= DWG_ERR_CRITICAL)
    return -1;
  n = (int)d.num_objects;
  dwg_free (&d);
  return n;
}
