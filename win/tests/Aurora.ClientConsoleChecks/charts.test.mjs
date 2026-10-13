import test from "node:test";
import assert from "node:assert/strict";
import {aggregateUsage} from "../../src/Aurora.Gateway/Auth/charts.mjs";
const start = new Date(2026, 9, 11);
const at = (day, hour = 12) => new Date(2026, 9, day, hour).toISOString();
const event = (model, amount, day = 11, extras = {}) => ({at:at(day), model, charged_tokens:amount, input_tokens:amount - 2, output_tokens:2, estimated:false, ...extras});

test("one day combines repeated models and preserves a separate stacked model", () => {
 const result = aggregateUsage([event("a",10),event("a",15),event("b",7)], start, 3);
 assert.equal(result.buckets[0].charge,32); assert.equal(result.buckets[0].count,3);
 assert.deepEqual([...result.buckets[0].models],[["a",{charge:25,count:2}],["b",{charge:7,count:1}]]);
 assert.notEqual(result.series[0].color,result.series[1].color);
});
test("the same actual model combines light and pro rather than creating variant segments", () => {
 const result = aggregateUsage([event("same",10,11,{variant:"light"}),event("same",20,11,{variant:"pro"})],start,3);
 assert.equal(result.series.length,1); assert.equal(result.buckets[0].models.get("same").charge,30);
});
test("every date remains present including zero days, with out-of-range events excluded", () => {
 const result=aggregateUsage([event("a",5,10),event("a",12,12),event("a",9,14)],start,3);
 assert.deepEqual(result.buckets.map(b=>b.charge),[0,12,0]); assert.deepEqual(result.buckets.map(b=>b.date.getDate()),[11,12,13]);
});
test("local midnight places late and early requests on their respective days", () => {
 const result=aggregateUsage([event("a",5,11,{at:at(11,23)}),event("a",7,12,{at:at(12,0)})],start,3);
 assert.deepEqual(result.buckets.map(b=>b.charge),[5,7,0]);
});
test("unknown provider values retain partial sums and uncertainty flags", () => {
 const result=aggregateUsage([event("a",10),event("b",40,11,{input_tokens:null,output_tokens:null,estimated:true})],start,3);
 const day=result.buckets[0]; assert.equal(day.charge,50); assert.equal(day.input,8); assert.equal(day.output,2);
 assert.equal(day.unknownInput,true); assert.equal(day.unknownOutput,true); assert.equal(day.estimated,true);
});
test("missing model has a truthful bucket without assigning a provider model", () => {
 const result=aggregateUsage([event("unknown",10),event(null,20)],start,3);
 assert.equal(result.series.length,1); assert.equal(result.series[0].name,"未确认模型"); assert.equal(result.buckets[0].models.get("未确认模型").charge,30);
});
test("model colors remain stable when a filter removes another model", () => {
 const records=[event("a",10),event("b",20)], domain=records.map(r=>r.model);
 const full=aggregateUsage(records,start,3,domain), filtered=aggregateUsage([records[1]],start,3,domain);
 assert.equal(full.series.find(s=>s.name==="b").color,filtered.series.find(s=>s.name==="b").color);
});
test("aggregation leaves server records, full model domain and date state unchanged", () => {
 const records=Object.freeze([Object.freeze(event("b",10)),Object.freeze(event("a",20))]), domain=Object.freeze(["b","a"]);
 const before=JSON.stringify(records), beforeTime=start.getTime(); aggregateUsage(records,start,3,domain);
 assert.equal(JSON.stringify(records),before); assert.equal(start.getTime(),beforeTime); assert.deepEqual(domain,["b","a"]);
});
