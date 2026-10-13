'use strict';
// Aurora's code-native geometry, encoded as PNG for nativeImage and the macOS app icon.
const zlib=require('node:zlib');
function crc(data){let c=0xffffffff;for(const byte of data){c^=byte;for(let i=0;i<8;i++)c=(c>>>1)^((c&1)?0xedb88320:0);}return (c^0xffffffff)>>>0;}
function chunk(type,data){const name=Buffer.from(type),length=Buffer.alloc(4),sum=Buffer.alloc(4);length.writeUInt32BE(data.length);sum.writeUInt32BE(crc(Buffer.concat([name,data])));return Buffer.concat([length,name,data,sum]);}
function contains(poly,x,y){let inside=false;for(let i=0,j=poly.length-1;i<poly.length;j=i++){const a=poly[i],b=poly[j];if((a[1]>y)!==(b[1]>y)&&x<(b[0]-a[0])*(y-a[1])/(b[1]-a[1])+a[0])inside=!inside;}return inside;}
function png(size=1024,tray=false){const polygons=[[[23,17],[41,17],[50,32],[41,47],[23,47],[14,32]]];for(const angle of [0,120,240]){const r=angle*Math.PI/180;polygons.push([[26,3],[38,3],[32,13]].map(([x,y])=>[32+(x-32)*Math.cos(r)-(y-32)*Math.sin(r),32+(x-32)*Math.sin(r)+(y-32)*Math.cos(r)]));}
 const row=size*4+1,data=Buffer.alloc(row*size);for(let y=0;y<size;y++)for(let x=0;x<size;x++){const i=y*row+1+x*4;const nx=(x+.5)/size,ny=(y+.5)/size;const px=(nx-.12)/.76*64,py=(ny-.12)/.76*64;const mark=polygons.some(p=>contains(p,px,py));const corner=Math.max(Math.abs(nx-.5)-.28,0)**2+Math.max(Math.abs(ny-.5)-.28,0)**2<=.22**2;if(tray){if(mark)data[i+3]=255;}else if(corner){const color=mark?[241,242,238]:[41,45,49];data[i]=color[0];data[i+1]=color[1];data[i+2]=color[2];data[i+3]=255;}}
 const ihdr=Buffer.alloc(13);ihdr.writeUInt32BE(size);ihdr.writeUInt32BE(size,4);ihdr[8]=8;ihdr[9]=6;return Buffer.concat([Buffer.from('89504e470d0a1a0a','hex'),chunk('IHDR',ihdr),chunk('IDAT',zlib.deflateSync(data)),chunk('IEND',Buffer.alloc(0))]);}
module.exports={png};
if(require.main===module)require('node:fs').writeFileSync(process.argv[2],png());
