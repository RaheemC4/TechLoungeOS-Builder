// WinPE has no desktop compositor. Render small premultiplied strips and
// stretch just the flat centre, keeping corners crisp and memory bounded.
#ifndef TLOS_SETUP_SKIN_H
#define TLOS_SETUP_SKIN_H
static Surface skin={0};
static uint32_t *rgba;
enum { STRIDE=112, ROWS=640 };
static int skinReady(HDC dc){
 if(skin.dc)return 1;
 BITMAPINFO info={0};
 info.bmiHeader.biSize=sizeof(BITMAPINFOHEADER);
 info.bmiHeader.biWidth=STRIDE;info.bmiHeader.biHeight=-ROWS;
 info.bmiHeader.biPlanes=1;info.bmiHeader.biBitCount=32;
 HDC scratch=CreateCompatibleDC(dc);if(!scratch)return 0;
 HBITMAP bitmap=CreateDIBSection(dc,&info,DIB_RGB_COLORS,(void**)&rgba,NULL,0);
 if(!bitmap){DeleteDC(scratch);return 0;}
 HGDIOBJ old=SelectObject(scratch,bitmap);
 if(!old||old==HGDI_ERROR){DeleteObject(bitmap);DeleteDC(scratch);return 0;}
 skin=(Surface){scratch,bitmap,old,STRIDE,ROWS};
 return 1;
}
static uint32_t colourPixel(COLORREF c,double alpha){
 unsigned a=(unsigned)(255*unit(alpha)+.5);
 return (a<<24)|((GetRValue(c)*a/255)<<16)|((GetGValue(c)*a/255)<<8)|(GetBValue(c)*a/255);
}
static const BLENDFUNCTION overPixel={AC_SRC_OVER,0,255,AC_SRC_ALPHA};
static void plate(HDC dc,int x,int y,int w,int h,int r,COLORREF top,COLORREF bottom,COLORREF edge,int shadow){
 if(w<2||h<2)return;
 if(r>w/2)r=w/2;
 if(r>h/2)r=h/2;
 int side=shadow+r,rows=h+shadow*2;
 if(contrast||2*side+1>STRIDE||rows>ROWS||!skinReady(dc)){
   rect(dc,x,y,w,h,r,top,edge);return;
 }
 GdiFlush();
 for(int j=0;j<rows;j++){
   int row=j-shadow;
   double dy=fmax(0,r+.5-fmin(row+1,h-row));
   COLORREF fill=blend(top,bottom,(double)row/(h-1));
   COLORREF line=blend(edge,top,.22*unit((double)row/h));
   uint32_t *out=rgba+j*STRIDE;
   for(int i=0;i<=side;i++){
     double dx=fmax(0,side-.5-i);
     double d=(dy==0?dx:dx==0?dy:sqrt(dx*dx+dy*dy))-r;
     uint32_t pixel;
     if(d<=-1.5)pixel=colourPixel(fill,1);
     else if(d<.5)pixel=colourPixel(blend(line,fill,-d-.5),.5-d);
     else pixel=shadow?colourPixel(RGB(4,2,13),.38*pow(1-unit(d/shadow),2)):0;
     out[i]=out[2*side-i]=pixel;
   }
 }
 AlphaBlend(dc,x-shadow,y-shadow,side,rows,skin.dc,0,0,side,rows,overPixel);
 if(w>r*2)AlphaBlend(dc,x+r,y-shadow,w-r*2,rows,skin.dc,side,0,1,rows,overPixel);
 AlphaBlend(dc,x+w-r,y-shadow,side,rows,skin.dc,side+1,0,side,rows,overPixel);
}
static void flat(HDC dc,int x,int y,int w,int h,int radius,COLORREF fill,COLORREF edge){
 plate(dc,x,y,w,h,radius,fill,fill,edge,0);
}
static void panelSurface(HDC dc,RECT r){
 COLORREF bg=contrast?GetSysColor(COLOR_WINDOW):RGB(39,36,54);
 plate(dc,r.left,r.top,r.right-r.left,r.bottom-r.top,24,bg,RGB(23,22,35),
       contrast?GetSysColor(COLOR_WINDOWTEXT):RGB(87,80,112),contrast?0:21);
}
static void rule(HDC dc,int x,int y,int width){
 RECT r={x,y,x+width,y+1};
 SetDCBrushColor(dc,contrast?GetSysColor(COLOR_WINDOWTEXT):RGB(64,60,81));
 FillRect(dc,&r,GetStockObject(DC_BRUSH));
}
// Small original symbols on a 24-unit grid. Distance to the stroke gives
// antialiasing without depending on installed icon fonts or a graphics driver.
enum {G_WINDOWS,G_FOLDER,G_TOOLS,G_MORE,G_POWER,G_USER,G_PC,G_LOCK,G_CHECK,
      G_LOGIN,G_HELLO,G_LEFT,G_RIGHT,G_RESTART,G_INFO,G_CLOSE,G_NEXT,G_KEY};
static void stroke(double x,double y,double u,double v,double weight){
 double dx=u-x,dy=v-y,len=dx*dx+dy*dy;
 int left=(int)fmax(0,floor(fmin(x,u)-weight)),right=(int)fmin(24,ceil(fmax(x,u)+weight));
 int top=(int)fmax(0,floor(fmin(y,v)-weight)),bottom=(int)fmin(24,ceil(fmax(y,v)+weight));
 for(int j=top;j<bottom;j++)for(int i=left;i<right;i++){
   double a=i+.5-x,b=j+.5-y,t=len>0?unit((a*dx+b*dy)/len):0;
   a-=t*dx;b-=t*dy;
   unsigned coverage=(unsigned)(255*unit(.5+.5*weight-sqrt(a*a+b*b))+.5);
   if(coverage>rgba[j*STRIDE+i])rgba[j*STRIDE+i]=coverage;
 }
}
static void curve(double x,double y,double rx,double ry,double start,double end,double weight){
 double a=start*.01745329252,step=(end-start)*.01745329252/28;
 double px=x+rx*cos(a),py=y+ry*sin(a);
 for(int i=0;i<28;i++){
   a+=step;double nx=x+rx*cos(a),ny=y+ry*sin(a);
   stroke(px,py,nx,ny,weight);px=nx;py=ny;
 }
}
static void symbol(HDC dc,int x,int y,int size,int kind,COLORREF colour){
 if(!skinReady(dc))return;
 GdiFlush();memset(rgba,0,24*STRIDE*sizeof(*rgba));
 #define LINE(a,b,c,d) stroke(a,b,c,d,1.8)
 #define ARC(a,b,c,d,s,e) curve(a,b,c,d,s,e,1.8)
 switch(kind){
 case G_WINDOWS:
   for(int j=3;j<21;j++)for(int i=3;i<21;i++)
     if((i<11||i>12)&&(j<11||j>12))rgba[j*STRIDE+i]=255;
   break;
 case G_FOLDER:
   LINE(4,5,9,5);LINE(9,5,12,8);LINE(12,8,20,8);ARC(20,10,2,2,-90,0);
   LINE(22,10,22,18);ARC(20,18,2,2,0,90);LINE(20,20,4,20);ARC(4,18,2,2,90,180);
   LINE(2,18,2,7);ARC(4,7,2,2,180,270);LINE(3,11,21,11);break;
 case G_TOOLS:
   ARC(16.5,7.5,5.3,5.3,155,280);LINE(17.4,2.3,14,6);LINE(14,6,18,10);
   LINE(18,10,21.7,6.6);ARC(16.5,7.5,5.3,5.3,-10,115);
   LINE(11.7,9.7,3.4,18);ARC(4.8,19.4,2,2,45,225);LINE(6.2,20.8,14.3,12.3);break;
 case G_MORE:
   ARC(12,12,9.5,9.5,0,360);for(int i=7;i<=17;i+=5)stroke(i,12,i,12,2.7);break;
 case G_POWER:ARC(12,13,8.8,8.8,-57,237);LINE(12,2,12,12);break;
 case G_USER:ARC(12,7.3,4.3,4.3,0,360);ARC(12,20.5,8,6,180,360);LINE(4,20.5,20,20.5);break;
 case G_PC:
   LINE(4,4,20,4);LINE(4,16,20,16);LINE(2,6,2,14);LINE(22,6,22,14);
   ARC(4,6,2,2,180,270);ARC(20,6,2,2,270,360);ARC(4,14,2,2,90,180);ARC(20,14,2,2,0,90);
   LINE(12,16,12,20);LINE(8,20,16,20);break;
 case G_LOCK:
   ARC(12,7,4.5,4.5,180,360);LINE(7.5,7,7.5,10);LINE(16.5,7,16.5,10);
   LINE(6,10,18,10);LINE(6,21,18,21);LINE(4,12,4,19);LINE(20,12,20,19);
   ARC(6,12,2,2,180,270);ARC(18,12,2,2,270,360);ARC(6,19,2,2,90,180);ARC(18,19,2,2,0,90);LINE(12,14,12,17);break;
 case G_LOGIN:LINE(3,12,14,12);LINE(9,7,14,12);LINE(9,17,14,12);LINE(13,4,20,4);LINE(20,4,20,20);LINE(13,20,20,20);break;
 case G_HELLO:ARC(12,12,9.6,9.6,0,360);LINE(8.5,9,8.5,10);LINE(15.5,9,15.5,10);ARC(12,13.5,4,3,14,166);break;
 case G_RIGHT:case G_LEFT:case G_NEXT:{
   int s=kind==G_LEFT?-1:1,p=kind==G_NEXT?15:19;
   if(kind!=G_NEXT)LINE(12-s*7,12,12+s*7,12);
   else{LINE(9,6,p,12);LINE(9,18,p,12);break;}
   LINE(12,5,12+s*7,12);LINE(12,19,12+s*7,12);break;
 }
 case G_RESTART:ARC(12,13,8.5,8.5,-128,173);LINE(6.8,4,6.8,9);LINE(6.8,9,12,9);break;
 case G_INFO:ARC(12,12,9.5,9.5,0,360);LINE(12,11,12,17);stroke(12,7,12,7,2.6);break;
 case G_CLOSE:LINE(6,6,18,18);LINE(6,18,18,6);break;
 case G_KEY:ARC(15.5,8.5,5.5,5.5,0,360);LINE(11,12,3,20);LINE(6,17,9,20);break;
 case G_CHECK:stroke(5,12,10,17,2.6);stroke(10,17,19,7,2.6);break;
 }
 #undef LINE
 #undef ARC
 for(int j=0;j<24;j++)for(int i=0;i<24;i++){
   uint32_t *p=&rgba[j*STRIDE+i];*p=colourPixel(colour,*p/255.);
 }
 AlphaBlend(dc,x,y,size,size,skin.dc,0,0,24,24,overPixel);
}
#endif
