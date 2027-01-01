// All drawing, child controls and pointer targets share the same layout.
#ifndef TLOS_SETUP_VIEWS_H
#define TLOS_SETUP_VIEWS_H
#include "SetupSkin.h"
static RECT box(int x,int y,int w,int h){return (RECT){x,y,x+w,y+h};}
static int widthOf(RECT r){return r.right-r.left;}
static int heightOf(RECT r){return r.bottom-r.top;}
static int middle(RECT r){return (r.top+r.bottom)/2;}
static COLORREF paper(void){return contrast?GetSysColor(COLOR_WINDOWTEXT):ink;}
static COLORREF hint(void){return contrast?paper():muted;}
static COLORREF tint(void){return contrast?paper():accent;}
static const COLORREF well=RGB(23,22,35);
static const COLORREF deepInk=RGB(32,20,61);
static COLORREF promptInk(void){return contrast?paper():RGB(161,154,182);}
static const wchar_t *fieldPrompt(int id){
 if(id==0)return L"Enter a username";
 if(id==1)return L"e.g. Home-PC";
 if(id==2)return helloAfterSetup?L"Enter a password":L"Leave blank for no password";
 return L"Enter the same password";
}
// WinPE can run without themed edit controls. Hints never enter the edit buffer.
static WNDPROC editProc[4];
static LRESULT CALLBACK inputProc(HWND edit,UINT msg,WPARAM wp,LPARAM lp){
 int id=GetDlgCtrlID(edit)-100;
 if((msg==WM_PAINT||msg==WM_PRINTCLIENT)&&GetFocus()!=edit&&!GetWindowTextLengthW(edit)){
   PAINTSTRUCT paint;
   HDC dc=wp?(HDC)wp:BeginPaint(edit,&paint);
   RECT area;GetClientRect(edit,&area);
   FillRect(dc,&area,contrast?GetSysColorBrush(COLOR_WINDOW):editBrush);
   SendMessageW(edit,EM_GETRECT,0,(LPARAM)&area);
   text(dc,area.left,area.top,widthOf(area),heightOf(area),
        fieldPrompt(id),device(15),0,promptInk());
   if(!wp)EndPaint(edit,&paint);
   return 0;
 }
 LRESULT result=CallWindowProcW(editProc[id],edit,msg,wp,lp);
 if(msg==WM_SETFOCUS||msg==WM_KILLFOCUS||msg==WM_SETFONT){
   InvalidateRect(edit,NULL,FALSE);
   // Keep Windows in charge of blinking, selection and horizontal scrolling.
   GUITHREADINFO info={.cbSize=sizeof(info)};
   if(GetFocus()==edit&&GetGUIThreadInfo(GetCurrentThreadId(),&info)&&info.hwndCaret==edit){
     RECT r=info.rcCaret;
     int width=max(2,device(2));
     if(widthOf(r)<width&&heightOf(r)>0&&CreateCaret(edit,NULL,width,heightOf(r))){
       SetCaretPos(r.left,r.top);
       ShowCaret(edit);
     }
   }
 }
 return result;
}
static RECT dockRect(int w,int h){return box((w-690)/2,h-(h<690?76:90),690,64);}
static RECT centred(int w,int h,int width,int height){
 return box((w-width)/2,(h-height-42)/2,width,height);
}
static RECT accountRect(int w,int h){return centred(w,h,692,h<690?430:508);}
static RECT fieldRect(int id,int w,int h){
 RECT r=accountRect(w,h);int small=h<690,col=(widthOf(r)-80)/2;
 int fieldW=id==2&&passwordState==BLANK?2*col+20:col;
 return box(r.left+30+(id%2)*(col+20),r.top+(small?101:125)+(id/2)*(small?72:84),fieldW,small?42:46);
}
static RECT bounds(int id,int w,int h){
 if(id<5){
   const int widths[]={184,108,112,108,120};
   RECT bar=dockRect(w,h);
   int x=bar.left+8;for(int i=0;i<id;i++)x+=widths[i]+(i==3?21:7);
   return box(x,bar.top+8,widths[id],48);
 }
 RECT r=accountRect(w,h);int small=h<690;
 if(id>=7){
   int height=small?53:60;
   return box(r.left+24,r.top+(small?224:271)+(id-7)*height,widthOf(r)-48,height);
 }
 return box(id==5?r.left+30:r.right-186,r.bottom-(small?62:74),id==5?108:156,small?42:46);
}
static int visibleDock(void){
 return panel==TOOLS?2:panel==MORE||panel==ABOUT?3:panel>=POWER?4:0;
}
static void focusOutline(HDC dc,RECT r,int id,COLORREF colour){
 if(keyboardFocus&&focus==id)focusRing(dc,r,11,contrast?GetSysColor(COLOR_HIGHLIGHT):colour);
}
static void actionButton(HDC dc,RECT r,int id,const wchar_t *label,int primary,int glyph,int danger){
 int disabled=id==6&&!passwordReady();
 double over=id<9?hover[id]:toolHover[id-200];
 double push=id<7?pressPose[id]:toolPress[id-200];
 if(disabled){primary=0;over=push=0;}
 int inset=reduced?0:(int)(2.5*push);
 InflateRect(&r,-inset,-inset);
 if(!reduced)OffsetRect(&r,0,-(int)round(over*(1-push)));
 COLORREF fg=primary?deepInk:ink;
 COLORREF a=primary?RGB(218,205,255):RGB(57,54,75),b=primary?RGB(185,160,255):RGB(46,44,61);
 if(danger){a=RGB(255,180,180);b=RGB(255,134,150);fg=RGB(63,13,25);}
 if(disabled){fg=contrast?GetSysColor(COLOR_GRAYTEXT):RGB(175,169,190);a=b=contrast?GetSysColor(COLOR_BTNFACE):RGB(53,50,67);}
 else if(contrast){fg=GetSysColor(COLOR_BTNTEXT);a=b=GetSysColor(COLOR_BTNFACE);}
 else{
   a=blend(blend(a,ink,.22*over),deepInk,.17*push);
   b=blend(blend(b,ink,.15*over),deepInk,.17*push);
 }
 int x=r.left,y=r.top,w=widthOf(r),h=heightOf(r);
 plate(dc,x,y,w,h,14,a,b,contrast?fg:blend(a,ink,primary?.46:.14),primary?6:0);
 if(glyph>=0){
   int right=glyph==G_RIGHT;
   int move=reduced?0:(int)round(3*over*(1-push));
   symbol(dc,right?r.right-40+move:x+15-move,middle(r)-12,24,glyph,fg);
   if(right)w-=24;else{x+=22;w-=22;}
 }
 alignedText(dc,x,y,w,h,label,15,1,fg,DT_CENTER);
 focusOutline(dc,r,id,primary?deepInk:accent);
}
static void toolbar(HDC dc,int w,int h){
 static const wchar_t *labels[]={L"Install Windows",L"Files",L"Tools",L"More",L"Power"};
 RECT bar=dockRect(w,h);
 plate(dc,bar.left,bar.top,widthOf(bar),heightOf(bar),22,contrast?GetSysColor(COLOR_WINDOW):RGB(37,34,51),
       RGB(21,19,32),contrast?paper():RGB(92,84,118),14);
 RECT selected=bounds(visibleDock(),w,h);
 int left=bar.left+(int)round(dockLeft),wide=(int)round(dockWidth);
 if(reduced){left=selected.left;wide=widthOf(selected);}
 for(int i=0;i<5;i++){
   RECT r=bounds(i,w,h);
   if(!contrast&&hover[i]>.01&&i!=visibleDock()){
     COLORREF bg=blend(RGB(31,28,42),RGB(70,63,92),hover[i]);
     flat(dc,r.left,r.top,widthOf(r),heightOf(r),15,bg,bg);
   }
   if(i==4&&!contrast){
     RECT line=box(r.left-11,r.top+12,1,24);
     SetDCBrushColor(dc,RGB(78,72,97));FillRect(dc,&line,GetStockObject(DC_BRUSH));
   }
 }
 int id=visibleDock(),down=reduced?0:(int)round(pressPose[id]*2);
 COLORREF top=blend(RGB(218,205,255),RGB(249,241,255),hover[id]*.64);
 if(contrast)top=GetSysColor(COLOR_HIGHLIGHT);
 plate(dc,left+down,bar.top+8+down,wide-2*down,48-2*down,15,top,RGB(181,157,254),contrast?top:RGB(231,219,255),0);
 for(int i=0;i<5;i++){
   RECT r=bounds(i,w,h);
   int cx=(r.left+r.right)/2,dy=reduced?0:(int)round(2*pressPose[i]-2*hover[i]);
   int lit=cx>=left&&cx<left+wide;
   COLORREF fg=contrast?(lit?GetSysColor(COLOR_HIGHLIGHTTEXT):paper()):lit?deepInk:blend(ink,RGB(255,255,255),hover[i]);
   int offset=i==0?12:i==1?19:i==2?19:i==3?17:18;
   symbol(dc,r.left+offset,middle(r)-12+dy,24,i,lit||contrast?fg:blend(RGB(203,192,231),ink,hover[i]));
   text(dc,r.left+offset+32,r.top+dy,widthOf(r)-offset-34,48,labels[i],15,1,fg);
   focusOutline(dc,r,i,lit?deepInk:accent);
 }
}
static void field(HDC dc,int id,int w,int h){
 const wchar_t *labels[]={L"Username",L"PC name",L"Password",L"Confirm password"};
 const int glyph[]={G_USER,G_PC,G_LOCK,G_KEY};
 RECT r=fieldRect(id,w,h);int x=r.left,y=r.top,wide=widthOf(r),tall=heightOf(r);
 int required=id==2&&helloAfterSetup;
 int mismatch=id==3&&confirmationWrong();
 COLORREF warning=contrast?paper():RGB(255,166,176);
 text(dc,x,y-27,wide,22,labels[id],14,1,paper());
 if(id==1||id==2)alignedText(dc,x,y-27,wide,22,required?L"Required for Hello":L"Optional",13,0,required?tint():hint(),DT_RIGHT);
 if(id==3){
   const wchar_t *status=mismatch?L"Doesn’t match":passwordState==MATCHED?L"Matches":
                         passwordState==INCOMPLETE?L"Keep typing":L"Required";
   alignedText(dc,x,y-27,wide,22,status,13,1,mismatch?warning:tint(),DT_RIGHT);
 }
 double active=unit(fieldFocus[id]+.2*typingPulse[id]+(id==3&&!reduced?.78*(1-confirmPose):0));
 COLORREF line=contrast?paper():blend(RGB(75,70,96),accent,active+.26*fieldHover[id]);
 if(contrast&&fieldFocus[id]>.5){
   flat(dc,x-3,y-3,wide+6,tall+6,15,paper(),paper());
 }else if(!contrast&&active>.01){
   COLORREF halo=blend(RGB(34,31,47),RGB(77,61,116),active);
   flat(dc,x-3,y-3,wide+6,tall+6,15,halo,halo);
 }
 flat(dc,x,y,wide,tall,12,contrast?GetSysColor(COLOR_WINDOW):well,mismatch?warning:line);
 symbol(dc,x+12,middle(r)-12,24,glyph[id],contrast?paper():blend(RGB(167,157,195),accent,active));
 if(!liveControls||!IsWindowVisible(inputs[id])){
   if(!liveControls||!GetWindowTextLengthW(inputs[id])){
     text(dc,x+46,y,wide-58,tall,fieldPrompt(id),15,0,promptInk());
     return;
   }
   wchar_t current[257]={0};
   if(id>=2){int count=GetWindowTextLengthW(inputs[id]);if(count>256)count=256;for(int i=0;i<count;i++)current[i]=0x2022;}
   else GetWindowTextW(inputs[id],current,257);
   text(dc,x+46,y,wide-58,tall,current,15,0,paper());
 }
}
static void option(HDC dc,int id,int w,int h,const wchar_t *title,const wchar_t *detail){
 RECT r=bounds(id,w,h);
 int cx=r.right-56,cy=middle(r);
 double pose=unit(checkPose[id-7]),over=hover[id];
 if(!contrast&&over>.01){
   COLORREF fill=blend(RGB(32,30,45),RGB(48,44,66),over);
   flat(dc,r.left,r.top,widthOf(r),heightOf(r),12,fill,fill);
 }
 symbol(dc,r.left+7,cy-12,24,id==7?G_LOGIN:G_HELLO,tint());
 text(dc,r.left+44,cy-22,widthOf(r)-116,23,title,15,1,paper());
 text(dc,r.left+44,cy+1,widthOf(r)-116,20,detail,13,0,hint());
 COLORREF track=blend(RGB(73,68,91),RGB(160,121,254),pose);
 COLORREF knob=RGB(255,254,255);
 if(contrast){track=GetSysColor(COLOR_WINDOW);knob=paper();}
 flat(dc,cx,cy-13,46,26,13,track,contrast?paper():blend(track,ink,.23));
 int shift=(int)round(20*pose);
 flat(dc,cx+3+shift,cy-10,20,20,10,knob,knob);
 if(pose>.66)symbol(dc,cx+1,cy-12,24,G_CHECK,contrast?paper():ink);
 focusOutline(dc,r,id,accent);
}
static void accountContent(HDC dc,int w,int h,double t){
 RECT r=accountRect(w,h);int x=r.left,y=r.top,small=h<690;
 panelSurface(dc,r);
 int cy=y+(small?37:53);
 if(!contrast){
   COLORREF rim=blend(RGB(209,174,255),RGB(248,222,255),.5+.5*sin(t*2.2));
   plate(dc,x+30,cy-26,52,52,26,RGB(172,127,255),RGB(86,53,171),rim,7);
   if(!reduced){
     int dx=(int)round(26*cos(t*1.05)),dy=(int)round(26*sin(t*1.05));
     flat(dc,x+54+dx,cy-2+dy,4,4,2,ink,ink);
   }
 }
 wchar_t name[2]={0};
 if(liveControls)GetWindowTextW(inputs[0],name,2);
 if(asciiLetter(*name)){
   if(*name>=L'a')*name-=32;
   int lift=reduced?0:(int)round(typingPulse[0]*3);
   alignedText(dc,x+30,cy-26-lift,52,52,name,24,1,paper(),DT_CENTER);
 }else symbol(dc,x+44,cy-12,24,G_USER,paper());
 if(formError==previewReady){
   text(dc,x+100,cy-31,540,36,L"Preview complete",small?24:28,1,paper());
   text(dc,x+100,cy+7,550,22,previewReady,14,0,hint());
 }else if(formError){
   COLORREF warning=contrast?paper():RGB(255,194,159);
   text(dc,x+100,cy-32,536,26,L"Check your details",18,1,warning);
   RECT area=box(x+100,cy-7,558,44);
   HGDIOBJ previous=SelectObject(dc,setupFont(dc,14,0));SetTextColor(dc,warning);
   DrawTextW(dc,formError,-1,&area,DT_WORDBREAK|DT_NOPREFIX);
   SelectObject(dc,previous);
 }else{
   text(dc,x+100,cy-31,540,36,L"Make this PC yours",small?24:28,1,paper());
   text(dc,x+100,cy+7,550,22,L"Choose a username to sign in to this PC.",14,0,hint());
 }
 for(int i=0;i<(passwordState==BLANK?3:4);i++)field(dc,i,w,h);
 option(dc,7,w,h,L"Sign in automatically",automaticSignin?L"Anyone who starts this PC can open your desktop.":L"Show the sign-in screen when this PC starts.");
 option(dc,8,w,h,L"Set up Windows Hello",L"Create a PIN after installation. This option needs a password.");
 rule(dc,x+30,bounds(7,w,h).bottom,widthOf(r)-60);
 rule(dc,x+30,r.bottom-(small?78:92),widthOf(r)-60);
 actionButton(dc,bounds(5,w,h),5,L"Back",0,G_LEFT,0);
 const wchar_t *next=passwordReady()?L"Next, choose where to install Windows.":
   passwordState==BLANK?L"Enter a password or turn off Windows Hello.":
   confirmationWrong()?L"Passwords don’t match. Try again.":L"Confirm your password to continue.";
 alignedText(dc,x+144,middle(bounds(6,w,h))-12,356,24,next,13,0,
             contrast||!confirmationWrong()?hint():RGB(255,166,176),DT_CENTER);
 actionButton(dc,bounds(6,w,h),6,L"Continue",1,G_RIGHT,0);
}
static RECT toolsRect(int w,int h){
 int rows=peToolCount>12?6:(peToolCount+1)/2;
 if(!rows)rows=3;
 RECT r=centred(w,h,w<920?w-64:838,h<690?132+52*rows:146+64*rows);
 if(h<690)OffsetRect(&r,0,8);
 return r;
}
static RECT menuRect(int w,int h){
 return centred(w,h,536,shownPanel()>=SHUT_CONFIRM?228:300);
}
static RECT toolBounds(int id,int w,int h){
 if(shownPanel()>TOOLS){
   RECT r=menuRect(w,h);
   if(shownPanel()>=SHUT_CONFIRM)return box(id==200?r.left+26:r.right-178,r.bottom-70,id==200?112:152,44);
   if(id==212)return box(r.right-67,r.top+19,42,42);
   if(shownPanel()==ABOUT)return box(r.left+26,r.bottom-68,112,44);
   return box(r.left+24,r.top+99+(id-200)*90,widthOf(r)-48,78);
 }
 RECT r=toolsRect(w,h);
 if(id==212)return box(r.right-65,r.top+14,42,42);
 if(id==213||id==214)return box(id==213?r.left+20:r.right-134,r.bottom-52,114,38);
 int small=h<690,slot=id-200,col=(widthOf(r)-52)/2,spacing=small?52:64;
 return box(r.left+20+(slot%2)*(col+12),r.top+(small?70:80)+(slot/2)*spacing,col,spacing-(small?4:8));
}
static int toolEnabled(int id){
 if(id<200||id>214||!panel)return 0;
 if(panel==ABOUT)return id==200||id==212;
 if(panel>TOOLS)return id==200||id==201||(id==212&&panel<SHUT_CONFIRM);
 if(id<212)return id-200+toolsPage*12<peToolCount;
 return id==212||(id==213&&toolsPage>0)||(id==214&&(toolsPage+1)*12<peToolCount);
}
static void closeButton(HDC dc,int w,int h){
 RECT r=toolBounds(212,w,h);
 COLORREF fill=contrast?GetSysColor(COLOR_WINDOW):blend(RGB(56,52,72),RGB(90,84,110),toolHover[12]);
 int padding=3+(int)round(toolPress[12]*2);
 InflateRect(&r,-padding,-padding);
 flat(dc,r.left,r.top,widthOf(r),heightOf(r),18,fill,contrast?paper():fill);
 symbol(dc,r.left+widthOf(r)/2-12,middle(r)-12,24,G_CLOSE,paper());
 focusOutline(dc,toolBounds(212,w,h),212,accent);
}
static void listButton(HDC dc,RECT r,int id,const wchar_t *label,const wchar_t *sub,HICON art,int glyph){
 int i=id-200;
 double over=toolHover[i],down=toolPress[i];
 int inset=reduced?0:(int)round(down*2);
 InflateRect(&r,-inset,-inset);
 COLORREF fill=contrast?GetSysColor(COLOR_WINDOW):blend(RGB(48,45,63),RGB(70,60,99),over);
 flat(dc,r.left,r.top,widthOf(r),heightOf(r),13,fill,contrast?paper():blend(RGB(61,57,79),RGB(125,109,168),over));
 int x=r.left,cy=middle(r),large=shownPanel()!=TOOLS;
 if(art)DrawIconEx(dc,x+15,cy-10,art,20,20,0,NULL,DI_NORMAL);
 else symbol(dc,x+(large?20:12),cy-12,24,glyph,tint());
 int offset=large?62:48,available=widthOf(r)-offset-32;
 SIZE extent={0};
 if(!large){
   HGDIOBJ previous=SelectObject(dc,setupFont(dc,14,1));
   GetTextExtentPoint32W(dc,label,(int)wcslen(label),&extent);
   SelectObject(dc,previous);
 }
 if(!large&&extent.cx>available){
   // Spend the category line on the tool name when it needs the space.
   RECT area=box(x+offset,cy-20,available,40);
   HGDIOBJ previous=SelectObject(dc,setupFont(dc,13,1));
   SetBkMode(dc,TRANSPARENT);SetTextColor(dc,paper());
   DrawTextW(dc,label,-1,&area,DT_NOPREFIX|DT_WORDBREAK|DT_END_ELLIPSIS);
   SelectObject(dc,previous);
 }else{
   text(dc,x+offset,cy-(large?25:21),available,large?27:23,label,large?17:14,1,paper());
   text(dc,x+offset,cy+1,available,large?24:20,sub,large?14:12,0,hint());
 }
 symbol(dc,r.right-31+(reduced?0:(int)round(3*over)),cy-12,24,G_NEXT,hint());
 focusOutline(dc,r,id,accent);
}
static void toolsContent(HDC dc,int w,int h){
 RECT r=toolsRect(w,h);int x=r.left+22,y=r.top,small=h<690;
 panelSurface(dc,r);
 text(dc,x,y+(small?5:10),widthOf(r)-118,38,L"Tools and recovery",25,1,paper());
 text(dc,x,y+(small?42:49),widthOf(r)-112,21,peToolTruncated?L"Some tools could not be listed. Check Files for the full collection.":L"Choose a utility included with this Windows image.",13,0,hint());
 closeButton(dc,w,h);
 for(int slot=0;slot<12;slot++){
   int index=toolsPage*12+slot;if(index>=peToolCount)break;
   PeTool *tool=&peTools[index];
   listButton(dc,toolBounds(200+slot,w,h),200+slot,tool->name,tool->group,tool->icon,G_TOOLS);
 }
 if(!peToolCount){
   symbol(dc,w/2-12,middle(r)-50,24,G_TOOLS,tint());
   alignedText(dc,r.left,middle(r)-12,widthOf(r),30,peMode?L"No tool shortcuts found":L"Tools appear when you boot from your media",18,1,paper(),DT_CENTER);
   alignedText(dc,r.left,middle(r)+22,widthOf(r),26,peMode?L"Try Files or return to Install Windows.":L"The available tools depend on your Windows image.",14,0,hint(),DT_CENTER);
   return;
 }
 if(toolEnabled(213))actionButton(dc,toolBounds(213,w,h),213,L"Previous",0,-1,0);
 if(toolEnabled(214))actionButton(dc,toolBounds(214,w,h),214,L"Next",0,-1,0);
 wchar_t count[80];if(peToolCount<=12)swprintf(count,80,L"%d %ls",peToolCount,peToolCount==1?L"tool":L"tools");
 else swprintf(count,80,L"%d tools     /     Page %d of %d",peToolCount,toolsPage+1,(peToolCount+11)/12);
 alignedText(dc,r.left,r.bottom-52,widthOf(r),38,count,13,0,hint(),DT_CENTER);
}
static void menuContent(HDC dc,int w,int h){
 RECT r=menuRect(w,h);int x=r.left+26,y=r.top;
 panelSurface(dc,r);
 if(shownPanel()>=SHUT_CONFIRM){
   int restart=shownPanel()==RESTART_CONFIRM;
   symbol(dc,x,y+29,24,restart?G_RESTART:G_POWER,contrast?paper():RGB(255,167,185));
   text(dc,x+38,y+20,418,40,restart?L"Restart this PC?":L"Shut down this PC?",25,1,paper());
   text(dc,x,y+75,476,26,L"Any unsaved setup choices will be lost.",16,0,paper());
   text(dc,x,y+102,476,24,L"Cancel to return to setup.",14,0,hint());
   actionButton(dc,toolBounds(200,w,h),200,L"Cancel",0,-1,0);
   actionButton(dc,toolBounds(201,w,h),201,restart?L"Restart":L"Shut down",1,-1,1);
   return;
 }
 closeButton(dc,w,h);
 if(shownPanel()==ABOUT){
   mark(dc,x,y+25,56,0);
   text(dc,x+72,y+23,344,32,L"TechLoungeOS",24,1,paper());
   text(dc,x+72,y+55,344,22,L"Windows installation and recovery",14,0,hint());
   text(dc,x,y+103,480,26,L"Create your local account here. Windows Setup will",15,0,paper());
   text(dc,x,y+129,480,26,L"ask where to install Windows before you proceed.",15,0,paper());
   text(dc,x,y+173,484,26,L"Press Ctrl + Alt + Home to return from a tool.",14,1,tint());
   actionButton(dc,toolBounds(200,w,h),200,L"Back",0,G_LEFT,0);return;
 }
 int power=shownPanel()==POWER;
 text(dc,x,y+14,405,44,power?L"Power":L"More options",26,1,paper());
 text(dc,x,y+54,448,24,power?L"You’ll be asked to confirm before leaving setup.":L"Find recovery tools or learn how setup works.",14,0,hint());
 listButton(dc,toolBounds(200,w,h),200,power?L"Restart":L"Tools and recovery",power?L"Turn this PC off and back on.":L"Open utilities from your Windows image.",NULL,power?G_RESTART:G_TOOLS);
 listButton(dc,toolBounds(201,w,h),201,power?L"Shut down":L"About this setup",power?L"Turn this PC off.":L"See what happens next and how to return.",NULL,power?G_POWER:G_INFO);
}
#endif
