# Patch an unannotated Revit PDF in place in the PDF object tree, never rasterize outputs.
from pathlib import Path
import sys, hashlib
from pypdf import PdfReader, PdfWriter
from pypdf.generic import NameObject
import pypdfium2 as pdfium

def require(ok, reason):
    if not ok:
        raise ValueError(reason)

def describe(doc):
    return (list(doc.page_labels), [(str(x.title), doc.get_destination_page_number(x)) for x in doc.outline],
            sorted((name,doc.get_destination_page_number(v)) for name,v in doc.named_destinations.items()))

def image(pdf, n):
    page=pdf[n]
    b=page.render(scale=0.65)
    h=hashlib.sha256(bytes(b.buffer)).digest()
    b.close()
    page.close()
    return h

folder=Path.cwd()
lines=(folder/'Replace.txt').read_text(encoding="utf-8-sig").splitlines()
src=Path(lines[0])
delta=folder/'Result.pdf'
out=folder/'Patched.pdf'
indexes=[int(n) for n in lines[1].split(',')]
ids=lines[2:]
a=PdfReader(src)
b=PdfReader(delta)
require(len(a.pages)==len(ids) and len(b.pages)==len(indexes) and len(set(indexes))==len(indexes),'page count')
for doc in (a,b):
    require(not doc.is_encrypted and not {'/AcroForm','/Perms','/OCProperties','/StructTreeRoot'}.intersection(doc.root_object),'unsupported document')
    require(not any(page.get('/Annots') for page in doc.pages),'linked or annotated sheets require native export')
meta=describe(a)
require(len(meta[1])==len(ids) and all(meta[1][i][0].startswith(code+' - ') and meta[1][i][1]==i for i,code in enumerate(ids)),'unexpected sheet order')
writer=PdfWriter(clone_from=a)
for j,i in enumerate(indexes):
    page=writer.pages[i]
    replacement=b.pages[j]
    require(0<=i<len(ids) and page.mediabox==replacement.mediabox and page.rotation==replacement.rotation and page.cropbox==replacement.cropbox,'geometry')
    # Retain the original indirect page reference used by bookmarks and destination names.
    for key in list(page):
        if key not in ('/Parent','/Type'):
            del page[key]
    for key in replacement:
        if key not in ('/Parent','/Type'):
            page[NameObject(key)]=replacement.raw_get(key).clone(writer)
writer.compress_identical_objects(remove_duplicates=False,remove_unreferenced=True)
with out.open('xb') as dest:
    writer.write(dest)
new=PdfReader(out)
require(describe(new)==meta,'bookmark or page label mismatch')
base=pdfium.PdfDocument(str(src))
part=pdfium.PdfDocument(str(delta))
result=pdfium.PdfDocument(str(out))
for i in range(len(ids)):
    expected=image(part,indexes.index(i)) if i in indexes else image(base,i)
    require(image(result,i)==expected, 'render mismatch on page '+str(i+1))
for doc in (base,part,result):
    doc.close()
print('OK',len(ids),'sheets,',len(indexes),'replaced, original labels and bookmarks')

