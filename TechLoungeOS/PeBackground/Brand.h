#ifndef TLOS_BRAND_H
#define TLOS_BRAND_H
// One cached pair of premultiplied surfaces shared by the full and compact layouts.
static Surface brand={0};
static int loadBrand(HDC reference){
 if(brand.dc)return 1;
 HRSRC res=FindResourceW(NULL,MAKEINTRESOURCEW(101),RT_RCDATA);
 if(!res||SizeofResource(NULL,res)!=256*512*4)return 0;
 const void *pixels=LockResource(LoadResource(NULL,res));
 if(!pixels)return 0;
 BITMAPINFO info={0};info.bmiHeader.biSize=sizeof(BITMAPINFOHEADER);
 info.bmiHeader.biWidth=256;info.bmiHeader.biHeight=-512;
 info.bmiHeader.biPlanes=1;info.bmiHeader.biBitCount=32;
 void *out=NULL;
 HBITMAP image=CreateDIBSection(reference,&info,DIB_RGB_COLORS,&out,NULL,0);
 if(!image)return 0;
 HDC context=CreateCompatibleDC(reference);
 HGDIOBJ old=context?SelectObject(context,image):NULL;
 if(!old||old==HGDI_ERROR){if(context)DeleteDC(context);DeleteObject(image);return 0;}
 memcpy(out,pixels,256*512*4);
 brand=(Surface){context,image,old,256,512};
 return 1;
}
static void mark(HDC dc,int x,int y,int size,double lift){
 if(!loadBrand(dc))return;
 BLENDFUNCTION mode={AC_SRC_OVER,0,255,AC_SRC_ALPHA};
 AlphaBlend(dc,x,y,size,size,brand.dc,0,0,256,256,mode);
 AlphaBlend(dc,x,y-(int)(lift*size+.5),size,size,brand.dc,0,256,256,256,mode);
}
#endif
